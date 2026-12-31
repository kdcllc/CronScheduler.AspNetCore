using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Diagnostics;
using CronScheduler.Extensions.Scheduler;

using Microsoft.Extensions.Logging;

namespace CronScheduler.Extensions.Internal;

/// <summary>
/// The single place where job runs are started, tracked and awaited.
/// </summary>
internal sealed class JobRunner
{
    private readonly ConcurrentDictionary<string, JobState> _states = new ConcurrentDictionary<string, JobState>();
    private readonly ISchedulerRegistration _registrations;
    private readonly IServiceProvider _services;
    private readonly ILogger<JobRunner> _logger;
    private readonly TimeProvider _timeProvider;
    private readonly RunHistoryStore? _history;
    private long _sequence;

    public JobRunner(
        ISchedulerRegistration registrations,
        IServiceProvider services,
        ILogger<JobRunner> logger,
        TimeProvider? timeProvider = null,
        RunHistoryStore? history = null)
    {
        _registrations = registrations ?? throw new ArgumentNullException(nameof(registrations));
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? TimeProvider.System;
        _history = history;
    }

    /// <summary>
    /// Gets or sets the callback that receives unhandled job exceptions.
    /// </summary>
    public Action<UnobservedTaskExceptionEventArgs>? ExceptionHandler { get; set; }

    /// <summary>
    /// Gets or sets the predicate that tells whether a job is paused; no job is paused when <see langword="null"/>.
    /// It is called under the job's state gate, so it must not block.
    /// </summary>
    internal Func<string, bool>? IsPaused { get; set; }

    /// <summary>
    /// Starts a run of the job, honoring its <see cref="OverlapPolicy"/>.
    /// </summary>
    /// <returns><see langword="true"/> when the run was started or queued; otherwise <see langword="false"/>.</returns>
    /// <remarks>A cron or immediate run of a paused job is not started; a rejected immediate run stays due.</remarks>
    public bool TryStart(
        string jobName,
        SchedulerTaskWrapper wrapper,
        JobTrigger trigger,
        DateTimeOffset scheduledTime,
        CancellationToken stoppingToken)
    {
        if (stoppingToken.IsCancellationRequested)
        {
            return false;
        }

        var state = _states.GetOrAdd(jobName, _ => new JobState());
        var request = new RunRequest(trigger, scheduledTime, stoppingToken, Activity.Current?.Context ?? default);

        lock (state.Gate)
        {
            // the job may have been paused after the scheduler loop picked it up; checked before the QueueOne slot.
            if (trigger != JobTrigger.Manual && IsPaused?.Invoke(jobName) == true)
            {
                RejectPaused(jobName, wrapper, trigger, scheduledTime);

                return false;
            }

            if (!state.Runs.IsEmpty && wrapper.OverlapPolicy != OverlapPolicy.Allow)
            {
                if (wrapper.OverlapPolicy == OverlapPolicy.QueueOne && state.Pending == null)
                {
                    state.Pending = request;
                    _logger.JobRunQueued(jobName);

                    return true;
                }

                CronSchedulerInstrumentation.RecordSkipped(jobName, CronSchedulerInstrumentation.OverlapReason);
                _logger.JobRunSkipped(jobName);

                return false;
            }

            Launch(state, jobName, wrapper.ScheduledJob, request);
        }

        return true;
    }

    /// <summary>
    /// Drops the pending cron or immediate run of a job that was paused. A pending manual run is kept.
    /// </summary>
    /// <returns><see langword="true"/> when a pending run was dropped; otherwise <see langword="false"/>.</returns>
    internal bool DropPendingOnPause(string jobName)
    {
        if (!_states.TryGetValue(jobName, out var state))
        {
            return false;
        }

        lock (state.Gate)
        {
            return DropPausedPendingRun(state, jobName);
        }
    }

    /// <summary>
    /// Runs <paramref name="action"/> under the job's state gate, so no start of the job is evaluated meanwhile.
    /// </summary>
    internal void WithStateGate(string jobName, Action action)
    {
        var state = _states.GetOrAdd(jobName, _ => new JobState());

        lock (state.Gate)
        {
            action();
        }
    }

    /// <summary>
    /// Gets the number of active runs of the job and whether a run is queued.
    /// </summary>
    internal (int ActiveRuns, bool HasPendingRun) GetActivity(string jobName)
    {
        if (!_states.TryGetValue(jobName, out var state))
        {
            return (0, false);
        }

        lock (state.Gate)
        {
            return (state.Runs.Count, state.Pending != null);
        }
    }

    /// <summary>
    /// Waits until all tracked runs complete or <paramref name="cancellationToken"/> is canceled.
    /// Exceptions of the runs are not propagated.
    /// </summary>
    public async Task WaitForRunsAsync(CancellationToken cancellationToken)
    {
        var canceled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        using (cancellationToken.Register(() => canceled.TrySetResult(true)))
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var running = _states.Values.SelectMany(s => s.Runs.Values).ToArray();

                if (running.Length == 0)
                {
                    return;
                }

                await Task.WhenAny(Task.WhenAll(running), canceled.Task).ConfigureAwait(false);
            }
        }
    }

    // must be called while holding state.Gate.
    private void Launch(JobState state, string jobName, IScheduledJob job, RunRequest request)
    {
        var id = Interlocked.Increment(ref _sequence);

        var run = Task.Run(() => RunAsync(jobName, job, request));

        // the continuation is never inlined, so it can't remove the entry before it is added.
        state.Runs[id] = run.ContinueWith(
            completed => Complete(state, jobName, id, completed),
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default);
    }

    private void RejectPaused(string jobName, SchedulerTaskWrapper wrapper, JobTrigger trigger, DateTimeOffset scheduledTime)
    {
        if (trigger != JobTrigger.Immediate)
        {
            CronSchedulerInstrumentation.RecordSkipped(jobName, CronSchedulerInstrumentation.PausedReason);

            return;
        }

        // the loop already moved past the immediate run; it never started, so it stays due and is not a skip.
        if (_registrations is SchedulerRegistration registration)
        {
            // lock order: state.Gate, then the registration's publish gate.
            registration.RestoreImmediate(jobName, wrapper, scheduledTime);

            return;
        }

        wrapper.IsImmediatePending = true;
        wrapper.NextRunTime = scheduledTime;
        wrapper.LastRunTime = default;
    }

    // the only place a pending run is dropped because its job is paused.
    // must be called while holding state.Gate.
    private static bool DropPausedPendingRun(JobState state, string jobName)
    {
        var trigger = state.Pending?.Trigger;

        if (trigger != JobTrigger.Cron && trigger != JobTrigger.Immediate)
        {
            return false;
        }

        state.Pending = null;
        CronSchedulerInstrumentation.RecordSkipped(jobName, CronSchedulerInstrumentation.PausedReason);

        return true;
    }

    private void Complete(JobState state, string jobName, long id, Task run)
    {
        // observes the fault of a run whose exception the handler did not observe.
        _ = run.Exception;

        lock (state.Gate)
        {
            // the scheduler loop can queue a cron run just after the job was paused.
            if (state.Pending != null && IsPaused?.Invoke(jobName) == true)
            {
                DropPausedPendingRun(state, jobName);
            }

            var pending = state.Pending;

            if (pending != null && state.Runs.Count == 1)
            {
                state.Pending = null;

                // the job may have been removed or replaced while the run was pending.
                if (!pending.StoppingToken.IsCancellationRequested
                    && _registrations.Jobs.TryGetValue(jobName, out var wrapper))
                {
                    // this continuation carries the activity of an earlier launcher, not of the run's queuer.
                    Activity.Current = null;
                    Launch(state, jobName, wrapper.ScheduledJob, pending);
                }
            }

            state.Runs.TryRemove(id, out _);
        }
    }

    private async Task RunAsync(string jobName, IScheduledJob job, RunRequest request)
    {
        var runId = Guid.NewGuid().ToString("N");

        var trigger = CronSchedulerInstrumentation.GetTriggerValue(request.Trigger);

        // a run started directly still has its queuer's activity as current; a pending run does not.
        var parentContext = Activity.Current == null ? request.ParentContext : default;
        using var activity = CronSchedulerInstrumentation.StartJobRun(jobName, trigger, runId, request.ScheduledTime, parentContext);

        // read once, so a listener that attaches during the run does not see an unmatched decrement.
        var countActive = CronSchedulerInstrumentation.JobActive.Enabled;

        if (countActive)
        {
            CronSchedulerInstrumentation.AddActive(jobName, 1);
        }

        var startTimestamp = _timeProvider.GetTimestamp();
        var failed = false;
        RunHistoryStore.Run? record = null;

        try
        {
            var startTime = _timeProvider.GetUtcNow();

            CronSchedulerInstrumentation.RecordStartDelay(jobName, trigger, startTime - request.ScheduledTime);

            record = _history?.Start(jobName, runId, request.Trigger, request.ScheduledTime, startTime);

            var execution = job is DescriptorJob descriptorJob
                ? descriptorJob.ExecuteAsync(jobName, runId, request.Trigger, request.ScheduledTime, startTime, request.StoppingToken)
                : DescriptorJob.InvokeAsync(job, _services, jobName, runId, request.Trigger, request.ScheduledTime, startTime, request.StoppingToken);

            await execution.ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            failed = true;
            RecordCompletion(record, startTimestamp, ex, request.StoppingToken);
            CronSchedulerInstrumentation.SetError(activity, ex);
            RecordEnd(jobName, trigger, startTimestamp, countActive, ex);

            // a run that the shutdown cancelled is not an unhandled exception.
            if (ex is OperationCanceledException && request.StoppingToken.IsCancellationRequested)
            {
                _logger.JobRunCanceled(jobName, runId);

                return;
            }

            _logger.JobRunFailed(jobName, runId, ex);

            var args = new UnobservedTaskExceptionEventArgs(
                ex as AggregateException ?? new AggregateException(ex));

            ExceptionHandler?.Invoke(args);

            if (!args.Observed)
            {
                throw;
            }
        }

        if (!failed)
        {
            RecordCompletion(record, startTimestamp, null, request.StoppingToken);
            RecordEnd(jobName, trigger, startTimestamp, countActive, null);
        }
    }

    private void RecordCompletion(RunHistoryStore.Run? record, long startTimestamp, Exception? error, CancellationToken stoppingToken)
    {
        if (record == null)
        {
            return;
        }

        var canceled = error is OperationCanceledException && stoppingToken.IsCancellationRequested;

        _history!.Complete(record, _timeProvider.GetUtcNow(), _timeProvider.GetElapsedTime(startTimestamp), error, canceled);
    }

    private void RecordEnd(string jobName, string trigger, long startTimestamp, bool countActive, Exception? error)
    {
        CronSchedulerInstrumentation.RecordDuration(jobName, trigger, _timeProvider.GetElapsedTime(startTimestamp), error);

        if (countActive)
        {
            CronSchedulerInstrumentation.AddActive(jobName, -1);
        }
    }

    private sealed class JobState
    {
        public object Gate { get; } = new object();

        public ConcurrentDictionary<long, Task> Runs { get; } = new ConcurrentDictionary<long, Task>();

        public RunRequest? Pending { get; set; }
    }

    private sealed class RunRequest
    {
        public RunRequest(JobTrigger trigger, DateTimeOffset scheduledTime, CancellationToken stoppingToken, ActivityContext parentContext)
        {
            ParentContext = parentContext;
            Trigger = trigger;
            ScheduledTime = scheduledTime;
            StoppingToken = stoppingToken;
        }

        public JobTrigger Trigger { get; }

        public DateTimeOffset ScheduledTime { get; }

        public CancellationToken StoppingToken { get; }

        public ActivityContext ParentContext { get; }
    }
}
