using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Diagnostics;
using CronScheduler.Extensions.Scheduler;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Primitives;

namespace CronScheduler.Extensions.Internal;

/// <summary>
/// The implementation for <see cref="BackgroundService"/> service.
/// </summary>
internal class SchedulerHostedService : BackgroundService
{
    private static readonly TimeSpan MaxSleep = TimeSpan.FromSeconds(30);

    // a custom ISchedulerRegistration has no wake signal, so it is polled.
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    private readonly ISchedulerRegistration _registrations;
    private readonly JobRunner _runner;
    private readonly TimeProvider _timeProvider;
    private readonly SchedulerControl? _control;

    // the occurrences of paused jobs already counted as skipped; written by the loop only,
    // concurrent so that HasPausedSkips can be read from another thread.
    private readonly ConcurrentDictionary<string, PausedSkips> _pausedSkips = new ConcurrentDictionary<string, PausedSkips>();

    /// <summary>
    /// Initializes a new instance of the <see cref="SchedulerHostedService"/> class.
    /// </summary>
    /// <param name="registrations">The registered jobs.</param>
    /// <param name="runner">The runner that starts and tracks job runs.</param>
    /// <param name="timeProvider">The clock of the scheduler; the system clock when not provided.</param>
    /// <param name="control">The pause state and manual runs; no job is paused when not provided.</param>
    public SchedulerHostedService(
        ISchedulerRegistration registrations,
        JobRunner runner,
        TimeProvider? timeProvider = null,
        SchedulerControl? control = null)
    {
        _control = control;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _registrations = registrations ?? throw new ArgumentNullException(nameof(registrations));
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _runner.ExceptionHandler = args => UnobservedTaskException?.Invoke(this, args);
    }

    public event EventHandler<UnobservedTaskExceptionEventArgs>? UnobservedTaskException;

    /// <summary>
    /// Gets whether skipped occurrences are tracked for the paused job.
    /// </summary>
    internal bool HasPausedSkips(string jobName)
    {
        return _pausedSkips.ContainsKey(jobName);
    }

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        // ExecuteAsync may begin after the start returns; a stored pause must be visible before that.
        _control?.ApplyStoredState();

        return base.StartAsync(cancellationToken);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        // cancels manual runs, as base.StopAsync does for scheduled ones.
        try
        {
            _control?.Stop();
        }
        finally
        {
            // a cancellation callback of a manual run may throw; the runs are still canceled and awaited.
            await base.StopAsync(cancellationToken).ConfigureAwait(false);

            await _runner.WaitForRunsAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var registration = _registrations as SchedulerRegistration;

        // subscribed before the flags are read, so a change in between is not lost.
        using var subscription = SubscribeToStore();
        _control?.ApplyStoredState();

        while (!stoppingToken.IsCancellationRequested)
        {
            // taken before the jobs are read, so a change made during the pass is not lost.
            var woken = registration?.GetWakeToken() ?? CancellationToken.None;

            _control?.RetryPendingSaves();

            ExecuteOnce(stoppingToken);

            // disposing unregisters from the wake token, so nothing accumulates on it between wakes.
            using var sleep = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, woken);

            try
            {
                await DelayAsync(GetSleepTime(registration == null ? PollInterval : MaxSleep), sleep.Token)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
            {
                // woken. Leaves the thread of the Wake() caller before the next pass.
                await Task.Yield();
            }
        }
    }

    private IDisposable? SubscribeToStore()
    {
        var store = _control?.Store;

        if (store == null)
        {
            return null;
        }

        return ChangeToken.OnChange(
            () => new GuardedChangeToken(
                store.GetChangeToken(),
                ex => _control!.LogStoreChangeFailed(ex)),
            () => _control!.OnStoreChanged());
    }

    private bool IsPaused(string jobName)
    {
        return _control?.IsPaused(jobName) == true;
    }

    private Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
#if NETSTANDARD2_0
        return _timeProvider.Delay(delay, cancellationToken);
#else
        return Task.Delay(delay, _timeProvider, cancellationToken);
#endif
    }

    private TimeSpan GetSleepTime(TimeSpan limit)
    {
        var now = _timeProvider.GetUtcNow();
        var sleep = limit;

        if (_control?.GetRetryDelay(now) is { } retry && retry < sleep)
        {
            sleep = retry;
        }

        foreach (var job in _registrations.Jobs)
        {
            var wrapper = job.Value;

            var due = wrapper.NextRunTime;

            if (IsPaused(job.Key))
            {
                // a paused job never runs here; the loop wakes for it only to count its skipped occurrences.
                if (!CronSchedulerInstrumentation.JobSkipped.Enabled)
                {
                    continue;
                }

                if (_pausedSkips.TryGetValue(job.Key, out var skips) && skips.Matches(wrapper))
                {
                    due = skips.Next;
                }
            }

            if (wrapper.LastRunTime != wrapper.NextRunTime && due - now < sleep)
            {
                sleep = due - now;
            }
        }

        // timers count whole milliseconds; rounding up avoids waking just before the occurrence.
        return TimeSpan.FromMilliseconds(Math.Max(1, Math.Ceiling(sleep.TotalMilliseconds)));
    }

    private void ExecuteOnce(CancellationToken stoppingToken)
    {
        var referenceTime = _timeProvider.GetUtcNow();

        var jobs = _registrations.Jobs;

        foreach (var job in jobs)
        {
            var wrapper = job.Value;

            if (IsPaused(job.Key))
            {
                CountPausedSkips(job.Key, wrapper, referenceTime);
                continue;
            }

            _pausedSkips.TryRemove(job.Key, out _);

            if (!wrapper.ShouldRun(referenceTime))
            {
                continue;
            }

            var scheduledTime = wrapper.NextRunTime;
            var trigger = wrapper.IsImmediatePending ? JobTrigger.Immediate : JobTrigger.Cron;
            wrapper.IsImmediatePending = false;

            wrapper.Increment();

            // MaxValue is never due again, so this is logged once.
            if (wrapper.NextRunTime == DateTimeOffset.MaxValue)
            {
                (_registrations as SchedulerRegistration)?.LogNoFutureOccurrence(job.Key, wrapper);
            }

            _runner.TryStart(job.Key, wrapper, trigger, scheduledTime, stoppingToken);
        }

        if (!_pausedSkips.IsEmpty)
        {
            foreach (var name in _pausedSkips.Keys.Where(n => !jobs.ContainsKey(n)).ToList())
            {
                _pausedSkips.TryRemove(name, out _);
            }
        }
    }

    // a paused job keeps its NextRunTime, so the occurrences already counted are tracked here.
    private void CountPausedSkips(string jobName, SchedulerTaskWrapper wrapper, DateTimeOffset referenceTime)
    {
        if (!CronSchedulerInstrumentation.JobSkipped.Enabled || !wrapper.ShouldRun(referenceTime))
        {
            return;
        }

        var next = _pausedSkips.TryGetValue(jobName, out var skips) && skips.Matches(wrapper)
            ? skips.Next
            : FirstSkipped(wrapper);

        while (next <= referenceTime)
        {
            CronSchedulerInstrumentation.RecordSkipped(jobName, CronSchedulerInstrumentation.PausedReason);
            next = NextAfter(wrapper, next);
        }

        _pausedSkips[jobName] = new PausedSkips(wrapper, next);
    }

    // an immediate run that never started stays due after Resume, so it is not a skip.
    private static DateTimeOffset FirstSkipped(SchedulerTaskWrapper wrapper)
    {
        return wrapper.IsImmediatePending ? NextAfter(wrapper, wrapper.NextRunTime) : wrapper.NextRunTime;
    }

    private static DateTimeOffset NextAfter(SchedulerTaskWrapper wrapper, DateTimeOffset from)
    {
        return wrapper.Schedule.GetNextOccurrence(from, wrapper.TimeZoneInfo) ?? DateTimeOffset.MaxValue;
    }

    private readonly struct PausedSkips
    {
        private readonly SchedulerTaskWrapper _wrapper;
        private readonly DateTimeOffset _nextRunTime;

        public PausedSkips(SchedulerTaskWrapper wrapper, DateTimeOffset next)
        {
            _wrapper = wrapper;
            _nextRunTime = wrapper.NextRunTime;
            Next = next;
        }

        /// <summary>
        /// Gets the first occurrence not counted yet.
        /// </summary>
        public DateTimeOffset Next { get; }

        // false after a reload replaced the job, or after a resume moved its schedule.
        public bool Matches(SchedulerTaskWrapper wrapper)
        {
            return ReferenceEquals(_wrapper, wrapper) && _nextRunTime == wrapper.NextRunTime;
        }
    }
}
