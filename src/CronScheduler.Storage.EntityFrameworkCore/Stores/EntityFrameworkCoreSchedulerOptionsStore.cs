using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Storage;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;

namespace CronScheduler.Storage.EntityFrameworkCore.Stores;

/// <summary>
/// The Entity Framework Core <see cref="ISchedulerOptionsStore"/>. Reads are served from a snapshot of the table.
/// </summary>
internal sealed class EntityFrameworkCoreSchedulerOptionsStore : ISchedulerOptionsStore
{
    private readonly Func<StoreContextLease> _createContext;
    private readonly bool _ownsContext;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;

    // guards _snapshot, _sequence and _state.
    private readonly object _sync = new object();
    private readonly object _loadGate = new object();
    private readonly object _schemaGate = new object();
    private readonly Dictionary<string, Entry> _snapshot = new Dictionary<string, Entry>(StringComparer.Ordinal);

    private long _sequence;
    private LoadState _state;
    private volatile bool _schemaReady;
    private CancellationTokenSource _changed = new CancellationTokenSource();

    public EntityFrameworkCoreSchedulerOptionsStore(
        Func<StoreContextLease> createContext,
        bool ownsContext,
        CronSchedulerStoreOptions options,
        TimeProvider timeProvider,
        ILogger logger)
    {
        _createContext = createContext;
        _ownsContext = ownsContext;
        Options = options;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    private enum LoadState
    {
        NotAttempted,
        Failed,
        Loaded
    }

    public CronSchedulerStoreOptions Options { get; }

    /// <summary>
    /// Gets or sets a test seam that runs between the database read of a poll and its merge.
    /// </summary>
    internal Func<Task>? AfterPollRead { get; set; }

    public StoredJobOptions? Get(string jobName)
    {
        EnsureLoaded();

        return Find(jobName);
    }

    public StoredJobOptions GetOrAdd(StoredJobOptions seed)
    {
        ArgumentNullException.ThrowIfNull(seed);

        EnsureLoaded();

        if (Find(seed.JobName) is { } known)
        {
            return known;
        }

        lock (_sync)
        {
            if (_state != LoadState.Loaded)
            {
                return seed;
            }
        }

        if (string.IsNullOrWhiteSpace(seed.CronSchedule))
        {
            return seed;
        }

        try
        {
            using var lease = Open();
            var entity = Insert(lease.Context, seed);

            return Publish(ToOptions(entity));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // another instance may have inserted the row first.
            try
            {
                using var lease = Open();

                if (Read(lease.Context, seed.JobName) is { } existing)
                {
                    return Publish(existing);
                }
            }
            catch (Exception readError) when (readError is not OutOfMemoryException)
            {
                _logger.StoreSeedFailed(seed.JobName, readError);

                return seed;
            }

            _logger.StoreSeedFailed(seed.JobName, ex);

            return seed;
        }
    }

    public StoredJobOptions SaveSchedule(StoredJobOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var now = UtcNow();

        return Write(options, rows => rows.ExecuteUpdate(setters => setters
            .SetProperty(e => e.CronSchedule, options.CronSchedule)
            .SetProperty(e => e.CronTimeZone, options.CronTimeZone)
            .SetProperty(e => e.UpdatedAtUtc, now)
            .SetProperty(e => e.Version, e => e.Version + 1)));
    }

    public StoredJobOptions SavePaused(StoredJobOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var now = UtcNow();

        return Write(options, rows => rows.ExecuteUpdate(setters => setters
            .SetProperty(e => e.IsPaused, options.IsPaused)
            .SetProperty(e => e.UpdatedAtUtc, now)
            .SetProperty(e => e.Version, e => e.Version + 1)));
    }

    public IChangeToken GetChangeToken()
    {
        return new CancellationChangeToken(Volatile.Read(ref _changed).Token);
    }

    /// <summary>
    /// Reads all rows, merges them into the snapshot and fires the change token when the snapshot changed.
    /// </summary>
    internal async Task PollAsync(CancellationToken cancellationToken)
    {
        try
        {
            long start;

            lock (_sync)
            {
                start = _sequence;
            }

            List<CronSchedulerJobEntity> rows;

            EnsureSchema();

            using (var lease = _createContext())
            {
                rows = await lease.Context.Set<CronSchedulerJobEntity>()
                    .AsNoTracking()
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
            }

            if (AfterPollRead is { } seam)
            {
                await seam().ConfigureAwait(false);
            }

            bool fire;

            lock (_sync)
            {
                var changed = false;
                var names = new HashSet<string>(StringComparer.Ordinal);

                foreach (var row in rows)
                {
                    names.Add(row.JobName);
                    changed |= Merge(ToOptions(row));
                }

                // an entry written after the read started may be a row that the read could not see.
                var removed = _snapshot
                    .Where(pair => pair.Value.Sequence <= start && !names.Contains(pair.Key))
                    .Select(pair => pair.Key)
                    .ToList();

                foreach (var name in removed)
                {
                    _snapshot.Remove(name);
                }

                fire = changed || removed.Count > 0 || _state == LoadState.Failed;
                _state = LoadState.Loaded;
            }

            if (fire)
            {
                Fire();
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && !cancellationToken.IsCancellationRequested)
        {
            _logger.StorePollFailed(ex);
        }
    }

    private static StoredJobOptions ToOptions(CronSchedulerJobEntity entity)
    {
        return new StoredJobOptions
        {
            JobName = entity.JobName,
            CronSchedule = entity.CronSchedule,
            CronTimeZone = entity.CronTimeZone,
            CronJitterSeed = entity.CronJitterSeed,
            RunImmediately = entity.RunImmediately,
            OverlapPolicy = entity.OverlapPolicy,
            UseScopePerRun = entity.UseScopePerRun,
            IsPaused = entity.IsPaused,
            Version = entity.Version
        };
    }

    private static StoredJobOptions Copy(StoredJobOptions row)
    {
        return new StoredJobOptions
        {
            JobName = row.JobName,
            CronSchedule = row.CronSchedule,
            CronTimeZone = row.CronTimeZone,
            CronJitterSeed = row.CronJitterSeed,
            RunImmediately = row.RunImmediately,
            OverlapPolicy = row.OverlapPolicy,
            UseScopePerRun = row.UseScopePerRun,
            IsPaused = row.IsPaused,
            Version = row.Version
        };
    }

    private static StoredJobOptions? Read(DbContext context, string jobName)
    {
        var entity = context.Set<CronSchedulerJobEntity>()
            .AsNoTracking()
            .FirstOrDefault(e => e.JobName == jobName);

        return entity == null ? null : ToOptions(entity);
    }

    private CronSchedulerJobEntity Insert(DbContext context, StoredJobOptions row)
    {
        var entity = new CronSchedulerJobEntity
        {
            JobName = row.JobName,
            CronSchedule = row.CronSchedule,
            CronTimeZone = row.CronTimeZone,
            CronJitterSeed = row.CronJitterSeed,
            RunImmediately = row.RunImmediately,
            OverlapPolicy = row.OverlapPolicy,
            UseScopePerRun = row.UseScopePerRun,
            IsPaused = row.IsPaused,
            Version = 1,
            UpdatedAtUtc = UtcNow()
        };

        context.Add(entity);
        context.SaveChanges();

        return entity;
    }

    private StoredJobOptions Write(StoredJobOptions options, Func<IQueryable<CronSchedulerJobEntity>, int> update)
    {
        using var lease = Open();
        var context = lease.Context;
        var rows = context.Set<CronSchedulerJobEntity>().Where(e => e.JobName == options.JobName);

        if (update(rows) == 0)
        {
            try
            {
                Insert(context, options);
            }
            catch (DbUpdateException)
            {
                // another instance inserted the row first.
                context.ChangeTracker.Clear();

                if (update(rows) == 0)
                {
                    throw;
                }
            }
        }

        var stored = Read(context, options.JobName)
            ?? throw new InvalidOperationException($"The row of job '{options.JobName}' was removed during the write.");

        lock (_sync)
        {
            Merge(stored);
        }

        return Copy(stored);
    }

    private StoreContextLease Open()
    {
        EnsureSchema();

        return _createContext();
    }

    private void EnsureSchema()
    {
        if (_schemaReady || !_ownsContext || !Options.EnsureCreated)
        {
            return;
        }

        lock (_schemaGate)
        {
            if (_schemaReady)
            {
                return;
            }

            using var lease = _createContext();
            var database = lease.Context.Database;

            if (!database.EnsureCreated() && !TableExists(lease.Context))
            {
                try
                {
                    database.GetService<IRelationalDatabaseCreator>().CreateTables();
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    // another instance may have created the table in between.
                    if (!TableExists(lease.Context))
                    {
                        throw;
                    }
                }
            }

            _schemaReady = true;
        }
    }

    // there is no provider independent catalog query, so the table is probed. The command goes straight to the
    // connection: EF Core logs a failed command as an error, and here a missing table is expected.
    private static bool TableExists(DbContext context)
    {
        var entityType = context.Model.FindEntityType(typeof(CronSchedulerJobEntity))!;
        var table = context.GetService<ISqlGenerationHelper>()
            .DelimitIdentifier(entityType.GetTableName()!, entityType.GetSchema());
        var database = context.Database;

        database.OpenConnection();

        try
        {
            using var command = database.GetDbConnection().CreateCommand();

            // the identifier is delimited by the provider and no row is read.
            command.CommandText = $"SELECT 1 FROM {table} WHERE 1 = 0";
            command.ExecuteScalar();

            return true;
        }
        catch (System.Data.Common.DbException)
        {
            return false;
        }
        finally
        {
            database.CloseConnection();
        }
    }

    private void EnsureLoaded()
    {
        lock (_sync)
        {
            if (_state != LoadState.NotAttempted)
            {
                return;
            }
        }

        lock (_loadGate)
        {
            lock (_sync)
            {
                if (_state != LoadState.NotAttempted)
                {
                    return;
                }
            }

            try
            {
                List<CronSchedulerJobEntity> rows;

                using (var lease = Open())
                {
                    rows = lease.Context.Set<CronSchedulerJobEntity>().AsNoTracking().ToList();
                }

                lock (_sync)
                {
                    foreach (var row in rows)
                    {
                        Merge(ToOptions(row));
                    }

                    _state = LoadState.Loaded;
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _logger.StoreLoadFailed(ex);

                lock (_sync)
                {
                    // a poll may have loaded the rows in the meantime.
                    if (_state == LoadState.NotAttempted)
                    {
                        _state = LoadState.Failed;
                    }
                }
            }
        }
    }

    private StoredJobOptions? Find(string jobName)
    {
        lock (_sync)
        {
            return _snapshot.TryGetValue(jobName, out var entry) ? Copy(entry.Row) : null;
        }
    }

    private StoredJobOptions Publish(StoredJobOptions row)
    {
        lock (_sync)
        {
            Merge(row);

            return Copy(_snapshot[row.JobName].Row);
        }
    }

    // must be called while holding _sync. A row replaces the served one only when it is newer.
    private bool Merge(StoredJobOptions row)
    {
        if (_snapshot.TryGetValue(row.JobName, out var current))
        {
            if (row.Version <= current.Row.Version)
            {
                // still a sign that the row exists, for a poll that is under way.
                _snapshot[row.JobName] = current with { Sequence = ++_sequence };

                return false;
            }
        }

        _snapshot[row.JobName] = new Entry(row, ++_sequence);

        return true;
    }

    // never called under _sync: the callbacks read the store.
    private void Fire()
    {
        Interlocked.Exchange(ref _changed, new CancellationTokenSource()).Cancel();
    }

    private DateTime UtcNow()
    {
        return _timeProvider.GetUtcNow().UtcDateTime;
    }

    private sealed record Entry(StoredJobOptions Row, long Sequence);
}
