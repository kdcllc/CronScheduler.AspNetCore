using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Cronos;

using CronScheduler.Extensions.Scheduler;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CronScheduler.Extensions.Internal;

internal class SchedulerRegistration : ISchedulerRegistration
{
    private readonly IOptionsMonitor<SchedulerOptions> _optionsMonitor;
    private readonly ILogger<SchedulerRegistration> _logger;
    private readonly ConcurrentDictionary<string, IScheduledJob> _jobs = new ConcurrentDictionary<string, IScheduledJob>();
    private readonly ConcurrentDictionary<string, SchedulerTaskWrapper> _wrappedJobs = new ConcurrentDictionary<string, SchedulerTaskWrapper>();
    private readonly ConcurrentDictionary<string, string[]> _scheduleFailures = new ConcurrentDictionary<string, string[]>();
    private readonly TimeProvider _timeProvider;

    // the names that had a schedule at least once since their last Remove; only they skip RunImmediately.
    private readonly ConcurrentDictionary<string, bool> _everScheduled = new ConcurrentDictionary<string, bool>();
    private readonly object _wakeGate = new object();

    // makes the read of a pending immediate run and the publish of its replacement wrapper one step.
    private readonly object _publishGate = new object();
    private CancellationTokenSource _wake = new CancellationTokenSource();

    public SchedulerRegistration(
        IOptionsMonitor<SchedulerOptions> optionsMonitor,
        IEnumerable<IScheduledJob> scheduledJobs,
        ILogger<SchedulerRegistration> logger)
        : this(optionsMonitor, scheduledJobs, logger, Array.Empty<JobDescriptor>(), null, null)
    {
    }

    public SchedulerRegistration(
        IOptionsMonitor<SchedulerOptions> optionsMonitor,
        IEnumerable<IScheduledJob> scheduledJobs,
        ILogger<SchedulerRegistration> logger,
        IEnumerable<JobDescriptor> descriptors,
        IServiceProvider? services,
        TimeProvider? timeProvider = null,
        SchedulerValidationSettings? validation = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
        _optionsMonitor = optionsMonitor ?? throw new ArgumentNullException(nameof(optionsMonitor));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        var jobDescriptors = descriptors.ToList();
        var descriptorNames = new HashSet<string>(jobDescriptors.Select(d => d.Name));

        // with startup validation, configuration errors are recorded for SchedulerValidator instead of thrown here.
        var deferFailures = validation?.Enabled == true;

        foreach (var job in scheduledJobs)
        {
            if (descriptorNames.Contains(job.Name))
            {
                _logger.DuplicateJobRegistration(job.Name);
                continue;
            }

            Register(job.Name, job, deferFailures);
        }

        foreach (var descriptor in jobDescriptors)
        {
            // the provider is only absent when there are no descriptors.
            Register(descriptor.Name, new DescriptorJob(descriptor, services!), deferFailures);
        }

        _optionsMonitor.OnChange((o, n) =>
        {
            if (!string.IsNullOrEmpty(n) && _jobs.TryGetValue(n!, out var job))
            {
                Reload(n!, job, o);
            }
        });
    }

    /// <summary>
    /// Raised with the job name after <see cref="Remove"/>.
    /// </summary>
    internal event Action<string>? Removed;

    public IReadOnlyDictionary<string, SchedulerTaskWrapper> Jobs => _wrappedJobs;

    /// <summary>
    /// Gets the configuration errors of the last add or update of each job, by job name.
    /// Startup validation reads it.
    /// </summary>
    internal IReadOnlyDictionary<string, string[]> ScheduleFailures => _scheduleFailures;

    /// <summary>
    /// Gets every registered job by its registration name, including jobs that could not be scheduled.
    /// </summary>
    internal IReadOnlyDictionary<string, IScheduledJob> RegisteredJobs => _jobs;

    public bool AddOrUpdate(IScheduledJob job, SchedulerOptions options)
    {
        return AddOrUpdate(job.Name, job, options);
    }

    public bool AddOrUpdate(string jobName, IScheduledJob job, SchedulerOptions options)
    {
        return AddJob(jobName, job, options);
    }

    public bool AddOrUpdate(IScheduledJob job)
    {
        return AddOrUpdate(job.Name, job);
    }

    public bool AddOrUpdate(string jobName, IScheduledJob job)
    {
        var options = _optionsMonitor.Get(jobName);

        return AddJob(jobName, job, options);
    }

    public bool Remove(string jobName)
    {
        _scheduleFailures.TryRemove(jobName, out _);
        _everScheduled.TryRemove(jobName, out _);

        var removed = _jobs.TryRemove(jobName, out _)
            && _wrappedJobs.TryRemove(jobName, out _);

        Removed?.Invoke(jobName);
        Wake();

        return removed;
    }

    /// <summary>
    /// Ends the current sleep of the scheduler loop, so it reads the jobs again.
    /// </summary>
    internal void Wake()
    {
        CancellationTokenSource previous;

        lock (_wakeGate)
        {
            previous = _wake;
            _wake = new CancellationTokenSource();
        }

        // no longer reachable by GetWakeToken; a token read before stays canceled after the dispose.
        previous.Cancel();
        previous.Dispose();
    }

    /// <summary>
    /// Gets the token that the next <see cref="Wake"/> cancels. Call it before reading <see cref="Jobs"/>.
    /// </summary>
    internal CancellationToken GetWakeToken()
    {
        lock (_wakeGate)
        {
            return _wake.Token;
        }
    }

    /// <summary>
    /// Makes the immediate run of a rejected start due again, on the wrapper the job has now:
    /// an options reload may have replaced <paramref name="rejected"/>.
    /// </summary>
    internal void RestoreImmediate(string jobName, SchedulerTaskWrapper rejected, DateTimeOffset scheduledTime)
    {
        // the caller holds the job's state gate; no state gate is ever taken while _publishGate is held.
        lock (_publishGate)
        {
            var wrapper = _wrappedJobs.TryGetValue(jobName, out var current) ? current : rejected;

            wrapper.IsImmediatePending = true;
            wrapper.NextRunTime = scheduledTime;
            wrapper.LastRunTime = default;
        }
    }

    /// <summary>
    /// Logs that the schedule of a running job has no occurrence left.
    /// </summary>
    internal void LogNoFutureOccurrence(string jobName, SchedulerTaskWrapper wrapper)
    {
        _logger.NoFutureOccurrence(jobName, wrapper.Schedule.ToString());
    }

    private void Register(string name, IScheduledJob job, bool deferFailures)
    {
        try
        {
            AddOrUpdate(name, job);
        }
        catch (Exception ex) when (deferFailures)
        {
            // kept so that a later options reload can schedule it.
            _jobs[name] = job;

            // parse errors are already recorded; this is a failure to read the options.
            _scheduleFailures.TryAdd(name, new[] { $"job '{name}': options cannot be read: {ex.Message}" });
        }
    }

    private void Reload(string name, IScheduledJob job, SchedulerOptions options)
    {
        if (string.IsNullOrEmpty(options.CronSchedule))
        {
            _logger.ScheduleReloadFailed(name, options.CronSchedule, null);

            return;
        }

        // a running schedule is not moved to local time because of an unknown zone.
        if (!string.IsNullOrEmpty(options.CronTimeZone) && _wrappedJobs.ContainsKey(name))
        {
            try
            {
                TimeZoneInfo.FindSystemTimeZoneById(options.CronTimeZone);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _logger.TimeZoneParseFailure(name, options.CronTimeZone, ex);
                _logger.ScheduleReloadFailed(name, options.CronSchedule, ex);

                return;
            }
        }

        try
        {
            AddJob(name, job, options);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // never throw out of the OnChange callback; the previous schedule stays.
            _logger.ScheduleReloadFailed(name, options.CronSchedule, ex);
        }
    }

    private bool AddJob(string name, IScheduledJob job, SchedulerOptions options)
    {
        _jobs[name] = job;

        // set before Create, which may throw.
        if (job is DescriptorJob descriptorJob)
        {
            descriptorJob.UseScopePerRun = options.UseScopePerRun;
        }

        var failures = new List<string>();
        SchedulerTaskWrapper? wrapped;
        DateTimeOffset currentTimeUtc;

        try
        {
            wrapped = Create(name, job, options, failures, out currentTimeUtc);
        }
        catch (Exception ex)
        {
            failures.Add($"job '{name}': CronSchedule '{options.CronSchedule}' is invalid: {ex.Message}");
            throw;
        }
        finally
        {
            // always replaced, so the entry describes the last add or update only.
            if (failures.Count > 0)
            {
                _scheduleFailures[name] = failures.ToArray();
            }
            else
            {
                _scheduleFailures.TryRemove(name, out _);
            }
        }

        if (wrapped == null)
        {
            return false;
        }

        lock (_publishGate)
        {
            // a first immediate run that has not started yet survives an update. Read here, not before
            // Create, so a run restored in the meantime is not lost.
            var runImmediately = _everScheduled.ContainsKey(name)
                ? _wrappedJobs.TryGetValue(name, out var previous) && previous.IsImmediatePending
                : options.RunImmediately;

            if (runImmediately)
            {
                wrapped.NextRunTime = currentTimeUtc;
                wrapped.IsImmediatePending = true;
            }

            _wrappedJobs[name] = wrapped;
            _everScheduled[name] = true;
        }

        Wake();

        return true;
    }

    private SchedulerTaskWrapper? Create(
        string jobName,
        IScheduledJob job,
        SchedulerOptions options,
        List<string> failures,
        out DateTimeOffset currentTimeUtc)
    {
        currentTimeUtc = _timeProvider.GetUtcNow();
        var timeZone = TimeZoneInfo.Local;

        if (!string.IsNullOrEmpty(options.CronTimeZone))
        {
            try
            {
                timeZone = TimeZoneInfo.FindSystemTimeZoneById(options.CronTimeZone);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _logger.TimeZoneParseFailure(jobName, options.CronTimeZone, ex);
                timeZone = TimeZoneInfo.Local;
                failures.Add($"job '{jobName}': unknown CronTimeZone '{options.CronTimeZone}'");
            }
        }

        if (string.IsNullOrEmpty(options.CronSchedule))
        {
            _logger.MissingCron(jobName, options.CronSchedule);
            failures.Add($"job '{jobName}': CronSchedule is empty");

            return null;
        }

        _logger.TimeZone(jobName, timeZone.Id);

        var format = options.CronSchedule.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Length == 6
            ? CronFormat.IncludeSeconds
            : CronFormat.Standard;

        var crontabSchedule = options.CronJitterSeed.HasValue
            ? CronExpression.Parse(options.CronSchedule, format, options.CronJitterSeed.Value)
            : CronExpression.Parse(options.CronSchedule, format);

        var nextOccurrence = crontabSchedule.GetNextOccurrence(currentTimeUtc, timeZone);

        if (nextOccurrence == null)
        {
            failures.Add($"job '{jobName}': CronSchedule '{options.CronSchedule}' has no future occurrence");
            _wrappedJobs.TryRemove(jobName, out _);
            _logger.NoFutureOccurrence(jobName, options.CronSchedule);
            Wake();

            return null;
        }

        return new SchedulerTaskWrapper(crontabSchedule, job, nextOccurrence.Value, timeZone, _timeProvider)
        {
            OverlapPolicy = options.OverlapPolicy
        };
    }
}
