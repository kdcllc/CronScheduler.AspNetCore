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
    // how often a reload reads the options again when a newer schedule was published in the meantime.
    private const int MaxRereads = 3;

    private readonly IOptionsMonitor<SchedulerOptions> _optionsMonitor;
    private readonly ILogger<SchedulerRegistration> _logger;
    private readonly ConcurrentDictionary<string, IScheduledJob> _jobs = new ConcurrentDictionary<string, IScheduledJob>();
    private readonly ConcurrentDictionary<string, SchedulerTaskWrapper> _wrappedJobs = new ConcurrentDictionary<string, SchedulerTaskWrapper>();
    private readonly ConcurrentDictionary<string, string[]> _scheduleFailures = new ConcurrentDictionary<string, string[]>();
    private readonly TimeProvider _timeProvider;

    // what each job was last scheduled from; written under _publishGate together with its wrapper.
    private readonly ConcurrentDictionary<string, JobDefinition> _definitions = new ConcurrentDictionary<string, JobDefinition>();

    // the jobs whose options were passed to AddOrUpdate and not reloaded since; written under _publishGate.
    private readonly ConcurrentDictionary<string, bool> _explicit = new ConcurrentDictionary<string, bool>();
    private readonly IOptionsMonitorCache<SchedulerOptions>? _optionsCache;

    // null with the default store, where configuration wins.
    private readonly SchedulerOptionsStoreState? _store;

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
        SchedulerValidationSettings? validation = null,
        IOptionsMonitorCache<SchedulerOptions>? optionsCache = null,
        SchedulerOptionsStoreState? store = null)
    {
        _optionsCache = optionsCache;
        _store = store?.IsDefault == false ? store : null;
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
        return AddJob(jobName, job, options, isExplicit: true);
    }

    public bool AddOrUpdate(IScheduledJob job)
    {
        return AddOrUpdate(job.Name, job);
    }

    public bool AddOrUpdate(string jobName, IScheduledJob job)
    {
        var options = _optionsMonitor.Get(jobName);

        return AddJob(jobName, job, options, isExplicit: false);
    }

    public bool Remove(string jobName)
    {
        bool removed;

        // a concurrent schedule edit must not publish a wrapper for the removed job.
        lock (_publishGate)
        {
            // cleared under the gate, so a concurrent edit cannot add them back.
            _scheduleFailures.TryRemove(jobName, out _);
            _everScheduled.TryRemove(jobName, out _);
            removed = _jobs.TryRemove(jobName, out _)
                && _wrappedJobs.TryRemove(jobName, out _);
            _definitions.TryRemove(jobName, out _);
            _explicit.TryRemove(jobName, out _);
        }

        Removed?.Invoke(jobName);
        Wake();

        return removed;
    }

    /// <summary>
    /// Gets the CRON format of an expression: 6 fields include seconds.
    /// </summary>
    internal static CronFormat GetCronFormat(string cronSchedule)
    {
        return cronSchedule.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Length == 6
            ? CronFormat.IncludeSeconds
            : CronFormat.Standard;
    }

    /// <summary>
    /// Parses a schedule the way registration does.
    /// </summary>
    internal static CronExpression ParseSchedule(string cronSchedule, int? jitterSeed)
    {
        var format = GetCronFormat(cronSchedule);

        return jitterSeed.HasValue
            ? CronExpression.Parse(cronSchedule, format, jitterSeed.Value)
            : CronExpression.Parse(cronSchedule, format);
    }

    /// <summary>
    /// Finds a time zone the way registration does; <see langword="null"/> or empty is the local zone.
    /// </summary>
    internal static TimeZoneInfo FindTimeZone(string? cronTimeZone)
    {
        return string.IsNullOrEmpty(cronTimeZone) ? TimeZoneInfo.Local : TimeZoneInfo.FindSystemTimeZoneById(cronTimeZone);
    }

    /// <summary>
    /// Reads the wrapper and the definition of a job as one consistent pair.
    /// </summary>
    internal (SchedulerTaskWrapper? Wrapper, JobDefinition? Definition) Read(string jobName)
    {
        lock (_publishGate)
        {
            _wrappedJobs.TryGetValue(jobName, out var wrapper);
            _definitions.TryGetValue(jobName, out var definition);

            return (wrapper, definition);
        }
    }

    /// <summary>
    /// Whether the current options of the job were passed to <c>AddOrUpdate</c>, not read from the options.
    /// </summary>
    internal bool IsExplicit(string jobName)
    {
        return _explicit.ContainsKey(jobName);
    }

    /// <summary>
    /// Reloads the options of one job, as a change signalled by its change token does.
    /// </summary>
    internal void ReloadFromStore(string jobName)
    {
        if (_optionsCache == null || !_jobs.TryGetValue(jobName, out var job))
        {
            return;
        }

        try
        {
            _optionsCache.TryRemove(jobName);
            Reload(jobName, job, _optionsMonitor.Get(jobName));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _logger.ScheduleReloadFailed(jobName, string.Empty, ex);
        }
    }

    /// <summary>
    /// Replaces the schedule of a registered job in memory, keeping its instance and overlap policy.
    /// </summary>
    /// <param name="jobName">The name of the job.</param>
    /// <param name="cronSchedule">The new expression text.</param>
    /// <param name="timeZone">The new time zone; <see langword="null"/> keeps the zone of the job, read under the publish gate.</param>
    /// <param name="parse">Parses the expression with the job's jitter seed and the applied zone; returns
    /// <see langword="null"/> to reject it. It is called under the publish gate.</param>
    /// <param name="change">The schedule before the change, and whether the expression has no future occurrence.</param>
    /// <returns><see langword="false"/> when the job is unknown, <paramref name="parse"/> rejected the expression
    /// or it has no future occurrence.</returns>
    internal bool TryReschedule(
        string jobName,
        string cronSchedule,
        TimeZoneInfo? timeZone,
        Func<int?, TimeZoneInfo, CronExpression?> parse,
        out (bool Known, bool NoFutureOccurrence, string CronSchedule, string TimeZone, string NewTimeZone) change)
    {
        return TryReschedule(jobName, cronSchedule, timeZone, parse, null, out change);
    }

    /// <summary>
    /// Does <see cref="TryReschedule(string, string, TimeZoneInfo?, Func{int?, TimeZoneInfo, CronExpression?}, out ValueTuple{bool, bool, string, string, string})"/>
    /// and calls <paramref name="save"/> under the publish gate with the new definition before it is published;
    /// <see langword="false"/> publishes nothing.
    /// </summary>
    internal bool TryReschedule(
        string jobName,
        string cronSchedule,
        TimeZoneInfo? timeZone,
        Func<int?, TimeZoneInfo, CronExpression?> parse,
        Func<JobDefinition, bool>? save,
        out (bool Known, bool NoFutureOccurrence, string CronSchedule, string TimeZone, string NewTimeZone) change)
    {
        change = (false, false, string.Empty, string.Empty, string.Empty);

        lock (_publishGate)
        {
            if (!_jobs.TryGetValue(jobName, out var job))
            {
                return false;
            }

            _wrappedJobs.TryGetValue(jobName, out var previous);

            if (!_definitions.TryGetValue(jobName, out var definition))
            {
                definition = new JobDefinition(new SchedulerOptions(), TimeZoneInfo.Local.Id);
            }

            // only a job that could not be scheduled has no zone object, just the recorded id.
            var zone = timeZone
                ?? previous?.TimeZoneInfo
                ?? (definition.CronTimeZone == TimeZoneInfo.Local.Id ? TimeZoneInfo.Local : FindTimeZone(definition.CronTimeZone));

            change = (true, false, definition.CronSchedule, previous?.TimeZoneInfo.Id ?? definition.CronTimeZone, zone.Id);

            var expression = parse(definition.CronJitterSeed, zone);
            if (expression == null)
            {
                return false;
            }

            var now = _timeProvider.GetUtcNow();
            var next = expression.GetNextOccurrence(now, zone);

            // an expression that never matches, such as February 30, has no next occurrence.
            if (!next.HasValue)
            {
                change.NoFutureOccurrence = true;

                return false;
            }

            var wrapper = new SchedulerTaskWrapper(expression, previous?.ScheduledJob ?? job, next.Value, zone, _timeProvider)
            {
                OverlapPolicy = previous?.OverlapPolicy ?? definition.OverlapPolicy
            };

            // as with a reload, an immediate run that has not started yet stays due.
            if (previous?.IsImmediatePending == true)
            {
                wrapper.NextRunTime = now;
                wrapper.IsImmediatePending = true;
            }

            var updated = definition.Override(cronSchedule, zone.Id);

            if (save?.Invoke(updated) == false)
            {
                return false;
            }

            _definitions[jobName] = updated;
            _wrappedJobs[jobName] = wrapper;
            _store?.For(jobName).CountPublish();
            _everScheduled[jobName] = true;
            _scheduleFailures.TryRemove(jobName, out _);
        }

        Wake();

        return true;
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

    // options read before a newer publish of the job are discarded and read again.
    private void Reload(string name, IScheduledJob job, SchedulerOptions options)
    {
        for (var rereads = 0; !TryReload(name, job, options); rereads++)
        {
            if (rereads == MaxRereads)
            {
                _logger.ScheduleReloadSuperseded(name);

                return;
            }

            // removed in the meantime.
            if (_optionsCache == null || !_jobs.TryGetValue(name, out var current))
            {
                return;
            }

            job = current;

            try
            {
                _optionsCache.TryRemove(name);
                options = _optionsMonitor.Get(name);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _logger.ScheduleReloadFailed(name, string.Empty, ex);

                return;
            }
        }
    }

    // false when the options are superseded, so nothing was published.
    private bool TryReload(string name, IScheduledJob job, SchedulerOptions options)
    {
        if (string.IsNullOrEmpty(options.CronSchedule))
        {
            _logger.ScheduleReloadFailed(name, options.CronSchedule, null);

            return true;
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

                return true;
            }
        }

        var superseded = false;

        try
        {
            AddJob(name, job, options, isExplicit: false, isReload: true, out superseded);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // never throw out of the OnChange callback; the previous schedule stays.
            _logger.ScheduleReloadFailed(name, options.CronSchedule, ex);
        }

        return !superseded;
    }

    private bool AddJob(string name, IScheduledJob job, SchedulerOptions options, bool isExplicit)
    {
        return AddJob(name, job, options, isExplicit, isReload: false, out _);
    }

    private bool AddJob(
        string name,
        IScheduledJob job,
        SchedulerOptions options,
        bool isExplicit,
        bool isReload,
        out bool superseded)
    {
        superseded = false;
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
            RecordUnscheduled(name, job, options, isExplicit);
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
            RecordUnscheduled(name, job, options, isExplicit);

            return false;
        }

        lock (_publishGate)
        {
            if (isReload && _store?.IsSuperseded(name, options) == true)
            {
                superseded = true;

                return false;
            }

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

            Accept(name, job, options, wrapped.TimeZoneInfo.Id, isExplicit);
            _wrappedJobs[name] = wrapped;
            _everScheduled[name] = true;

            if (isReload)
            {
                _store?.For(name).CountPublish();
            }
        }

        Wake();

        return true;
    }

    // the only place an add or update changes the job; must be called while holding _publishGate.
    private void Accept(string name, IScheduledJob job, SchedulerOptions options, string timeZone, bool isExplicit)
    {
        if (isExplicit)
        {
            _explicit[name] = true;
        }
        else
        {
            _explicit.TryRemove(name, out _);
        }

        _jobs[name] = job;
        _definitions[name] = new JobDefinition(options, timeZone);

        if (job is DescriptorJob descriptorJob)
        {
            descriptorJob.UseScopePerRun = options.UseScopePerRun;
        }
    }

    // a job that keeps its previous wrapper is left unchanged by a failed update.
    private void RecordUnscheduled(string name, IScheduledJob job, SchedulerOptions options, bool isExplicit)
    {
        string timeZone;

        try
        {
            timeZone = FindTimeZone(options.CronTimeZone).Id;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            timeZone = TimeZoneInfo.Local.Id;
        }

        lock (_publishGate)
        {
            if (!_wrappedJobs.ContainsKey(name))
            {
                Accept(name, job, options, timeZone, isExplicit);
            }
        }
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
                timeZone = FindTimeZone(options.CronTimeZone);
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

        var crontabSchedule = ParseSchedule(options.CronSchedule, options.CronJitterSeed);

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

/// <summary>
/// The values of the <see cref="SchedulerOptions"/> a job was scheduled from, which its wrapper does not hold.
/// </summary>
internal sealed class JobDefinition
{
    public JobDefinition(SchedulerOptions options, string cronTimeZone)
    {
        CronSchedule = options.CronSchedule ?? string.Empty;
        CronTimeZone = cronTimeZone;
        CronJitterSeed = options.CronJitterSeed;
        RunImmediately = options.RunImmediately;
        UseScopePerRun = options.UseScopePerRun;
        OverlapPolicy = options.OverlapPolicy;
    }

    private JobDefinition(JobDefinition source, string cronSchedule, string cronTimeZone)
    {
        CronSchedule = cronSchedule;
        CronTimeZone = cronTimeZone;
        CronJitterSeed = source.CronJitterSeed;
        RunImmediately = source.RunImmediately;
        UseScopePerRun = source.UseScopePerRun;
        OverlapPolicy = source.OverlapPolicy;
        ScheduleOverridden = true;
    }

    public string CronSchedule { get; }

    public string CronTimeZone { get; }

    public int? CronJitterSeed { get; }

    public bool RunImmediately { get; }

    public bool UseScopePerRun { get; }

    public OverlapPolicy OverlapPolicy { get; }

    public bool ScheduleOverridden { get; }

    public JobDefinition Override(string cronSchedule, string cronTimeZone)
    {
        return new JobDefinition(this, cronSchedule, cronTimeZone);
    }
}
