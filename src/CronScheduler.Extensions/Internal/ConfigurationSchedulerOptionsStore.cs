using System;
using System.Collections.Generic;
using System.Threading;

using CronScheduler.Extensions.Storage;

using Microsoft.Extensions.Primitives;

namespace CronScheduler.Extensions.Internal;

/// <summary>
/// The default <see cref="ISchedulerOptionsStore"/>: configuration always wins, and schedule edits and pause state
/// are kept in memory by job name only. It never writes a file.
/// </summary>
internal sealed class ConfigurationSchedulerOptionsStore : ISchedulerOptionsStore
{
    private readonly object _gate = new object();
    private readonly Dictionary<string, StoredJobOptions> _rows = new Dictionary<string, StoredJobOptions>(StringComparer.Ordinal);

    public StoredJobOptions? Get(string jobName)
    {
        lock (_gate)
        {
            return _rows.TryGetValue(jobName, out var row) ? Copy(row) : null;
        }
    }

    // nothing is stored, so an options reload still replaces an edit.
    public StoredJobOptions GetOrAdd(StoredJobOptions seed)
    {
        return seed;
    }

    public StoredJobOptions SaveSchedule(StoredJobOptions options)
    {
        return Save(options, row =>
        {
            row.CronSchedule = options.CronSchedule;
            row.CronTimeZone = options.CronTimeZone;
        });
    }

    public StoredJobOptions SavePaused(StoredJobOptions options)
    {
        return Save(options, row => row.IsPaused = options.IsPaused);
    }

    public IChangeToken GetChangeToken()
    {
        return new CancellationChangeToken(CancellationToken.None);
    }

    internal static StoredJobOptions Copy(StoredJobOptions source)
    {
        return new StoredJobOptions
        {
            JobName = source.JobName,
            CronSchedule = source.CronSchedule,
            CronTimeZone = source.CronTimeZone,
            CronJitterSeed = source.CronJitterSeed,
            RunImmediately = source.RunImmediately,
            OverlapPolicy = source.OverlapPolicy,
            UseScopePerRun = source.UseScopePerRun,
            IsPaused = source.IsPaused,
            Version = source.Version
        };
    }

    private StoredJobOptions Save(StoredJobOptions options, Action<StoredJobOptions> update)
    {
        lock (_gate)
        {
            if (_rows.TryGetValue(options.JobName, out var row))
            {
                update(row);
                row.Version++;
            }
            else
            {
                row = Copy(options);
                row.Version = 1;
                _rows[row.JobName] = row;
            }

            return Copy(row);
        }
    }
}
