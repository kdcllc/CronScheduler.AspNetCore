using System;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading;

using CronScheduler.Extensions.Scheduler;
using CronScheduler.Extensions.Storage;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CronScheduler.Extensions.Internal;

/// <summary>
/// The registered options store and what the scheduler last took from it, by job name.
/// </summary>
internal sealed class SchedulerOptionsStoreState
{
    private readonly ConcurrentDictionary<string, Entry> _entries = new ConcurrentDictionary<string, Entry>(StringComparer.Ordinal);

    // the publish counter of the job as it was before the row of each options instance was read.
    private readonly ConditionalWeakTable<SchedulerOptions, StrongBox<long>> _readAt = new ConditionalWeakTable<SchedulerOptions, StrongBox<long>>();

    public SchedulerOptionsStoreState(ISchedulerOptionsStore store)
    {
        Store = store ?? throw new ArgumentNullException(nameof(store));
    }

    public ISchedulerOptionsStore Store { get; }

    /// <summary>
    /// Gets whether the store is the default one, so configuration wins and nothing is merged back.
    /// </summary>
    public bool IsDefault => Store is ConfigurationSchedulerOptionsStore;

    public Entry For(string jobName)
    {
        return _entries.GetOrAdd(jobName, _ => new Entry());
    }

    /// <summary>
    /// Remembers the publish counter of the job. Call it before the row for <paramref name="options"/> is read.
    /// </summary>
    public void CaptureRead(string jobName, SchedulerOptions options)
    {
        var published = For(jobName).Published;

        _readAt.GetValue(options, _ => new StrongBox<long>(published));
    }

    /// <summary>
    /// Whether a schedule of the job was published since the row for <paramref name="options"/> was read.
    /// </summary>
    public bool IsSuperseded(string jobName, SchedulerOptions options)
    {
        return _readAt.TryGetValue(options, out var readAt) && For(jobName).Published != readAt.Value;
    }

    /// <summary>
    /// The versions of a job's row. They are never reset.
    /// </summary>
    internal sealed class Entry
    {
        private long _published;

        // counts the schedule publishes; changed under the publish gate of the registration.
        public long Published => Interlocked.Read(ref _published);

        // schedule side: guarded by a lock on the entry.
        public long ScheduleVersion { get; set; }

        public StoredJobOptions? LastRow { get; set; }

        public bool RowSeen { get; set; }

        public long? InvalidLoggedVersion { get; set; }

        // paused side: read and written by SchedulerControl under its gate.
        // below every stored version, so a row with version 0 is applied too.
        public long PausedVersion { get; set; } = -1;

        public bool PausedObserved { get; set; }

        public void CountPublish()
        {
            Interlocked.Increment(ref _published);
        }
    }
}

/// <summary>
/// Applies the stored row of a job onto its named <see cref="SchedulerOptions"/>, and seeds the row from
/// configuration when there is none.
/// </summary>
internal sealed class SchedulerOptionsStoreBinding : IPostConfigureOptions<SchedulerOptions>
{
    private readonly SchedulerOptionsStoreState _state;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger? _logger;

    public SchedulerOptionsStoreBinding(
        SchedulerOptionsStoreState state,
        TimeProvider? timeProvider = null,
        ILogger<SchedulerRegistration>? logger = null)
    {
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _timeProvider = timeProvider ?? TimeProvider.System;
        _logger = logger;
    }

    public void PostConfigure(string? name, SchedulerOptions options)
    {
        if (string.IsNullOrEmpty(name) || _state.IsDefault)
        {
            return;
        }

        var jobName = name!;
        var entry = _state.For(jobName);
        _state.CaptureRead(jobName, options);
        var row = _state.Store.Get(jobName);

        if (row == null)
        {
            bool seeded;

            lock (entry)
            {
                seeded = entry.ScheduleVersion > 0 || entry.RowSeen;
            }

            if (seeded)
            {
                // deleted while the host runs: nothing is written until the next startup.
                _logger?.StoreRowMissing(jobName);

                lock (entry)
                {
                    Apply(entry.LastRow, options);
                }

                return;
            }

            var seed = CreateSeed(jobName, options);

            // an invalid seed is never written; the configured values fail startup validation.
            if (!IsValid(seed))
            {
                return;
            }

            row = _state.Store.GetOrAdd(seed);
        }

        var valid = IsValid(row);

        lock (entry)
        {
            entry.RowSeen = true;

            if (row.Version < entry.ScheduleVersion)
            {
                Apply(entry.LastRow, options);

                return;
            }

            if (!valid)
            {
                if (entry.InvalidLoggedVersion != row.Version)
                {
                    entry.InvalidLoggedVersion = row.Version;
                    _logger?.StoredRowInvalid(jobName, row.Version, row.CronSchedule, row.CronTimeZone);
                }

                Apply(entry.LastRow, options);

                return;
            }

            Apply(row, options);
            entry.LastRow = ConfigurationSchedulerOptionsStore.Copy(row);
            entry.ScheduleVersion = row.Version;
        }
    }

    private static StoredJobOptions CreateSeed(string jobName, SchedulerOptions options)
    {
        return new StoredJobOptions
        {
            JobName = jobName,
            CronSchedule = options.CronSchedule,
            CronTimeZone = options.CronTimeZone,
            CronJitterSeed = options.CronJitterSeed,
            RunImmediately = options.RunImmediately,
            OverlapPolicy = options.OverlapPolicy,
            UseScopePerRun = options.UseScopePerRun
        };
    }

    private static void Apply(StoredJobOptions? row, SchedulerOptions options)
    {
        if (row == null)
        {
            return;
        }

        options.CronSchedule = row.CronSchedule;
        options.CronTimeZone = row.CronTimeZone;
        options.CronJitterSeed = row.CronJitterSeed;
        options.RunImmediately = row.RunImmediately;
        options.OverlapPolicy = row.OverlapPolicy;
        options.UseScopePerRun = row.UseScopePerRun;
    }

    private bool IsValid(StoredJobOptions row)
    {
        if (string.IsNullOrWhiteSpace(row.CronSchedule))
        {
            return false;
        }

        try
        {
            var expression = SchedulerRegistration.ParseSchedule(row.CronSchedule, row.CronJitterSeed);
            var zone = SchedulerRegistration.FindTimeZone(row.CronTimeZone);

            return expression.GetNextOccurrence(_timeProvider.GetUtcNow(), zone) != null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return false;
        }
    }
}
