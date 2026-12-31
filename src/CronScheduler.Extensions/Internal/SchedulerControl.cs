using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Scheduler;
using CronScheduler.Extensions.Storage;

using Microsoft.Extensions.Logging;

namespace CronScheduler.Extensions.Internal;

/// <summary>
/// The <see cref="ISchedulerControl"/> of the scheduler. The paused state is kept in memory by job name,
/// so it survives an options reload. A paused job can still be triggered manually.
/// The paused state and schedule edits are kept in memory unless an options store is registered with
/// <c>UseOptionsStore</c> (or <c>UseSqliteStore</c> / <c>UseEntityFrameworkCoreStore</c>), which saves them.
/// </summary>
internal sealed class SchedulerControl : ISchedulerControl
{
    /// <summary>
    /// How often a failed save of the paused state is retried.
    /// </summary>
    internal static readonly TimeSpan SaveRetryInterval = TimeSpan.FromSeconds(30);

    // the pause or resume that is not saved yet; it wins over the stored value. Guarded by _gate.
    private readonly ConcurrentDictionary<string, PendingPause> _pending = new ConcurrentDictionary<string, PendingPause>();
    private readonly SchedulerOptionsStoreState? _store;
    private readonly ILogger? _logger;
    private readonly ConcurrentDictionary<string, bool> _paused = new ConcurrentDictionary<string, bool>();
    private readonly CancellationTokenSource _stopping = new CancellationTokenSource();
    private readonly object _gate = new object();
    private readonly ISchedulerRegistration _registrations;
    private readonly JobRunner _runner;
    private readonly TimeProvider _timeProvider;

    public SchedulerControl(
        ISchedulerRegistration registrations,
        JobRunner runner,
        TimeProvider? timeProvider = null,
        SchedulerOptionsStoreState? store = null,
        ILogger<SchedulerControl>? logger = null)
    {
        _store = store;
        _logger = logger;
        _registrations = registrations ?? throw new ArgumentNullException(nameof(registrations));
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _timeProvider = timeProvider ?? TimeProvider.System;

        _runner.IsPaused = IsPaused;

        if (registrations is SchedulerRegistration registration)
        {
            registration.Removed += name =>
            {
                _paused.TryRemove(name, out _);
                _pending.TryRemove(name, out _);
            };
        }
    }

    public Task<bool> TriggerAsync(string jobName, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<bool>(cancellationToken);
        }

        if (!_registrations.Jobs.TryGetValue(jobName, out var wrapper))
        {
            return Task.FromResult(false);
        }

        // the caller's token cancels the request only; the run is canceled when the scheduler stops.
        var started = _runner.TryStart(jobName, wrapper, JobTrigger.Manual, _timeProvider.GetUtcNow(), _stopping.Token);

        return Task.FromResult(started);
    }

    public bool Pause(string jobName)
    {
        lock (_gate)
        {
            if (!_registrations.Jobs.ContainsKey(jobName))
            {
                return false;
            }

            var changed = _paused.TryAdd(jobName, true);

            // a Remove that ran in between has already cleared the paused state, so don't leave a stale entry.
            if (!_registrations.Jobs.ContainsKey(jobName))
            {
                _paused.TryRemove(jobName, out _);

                return false;
            }

            // inside the gate, so a concurrent Resume cannot come between the two.
            _runner.DropPendingOnPause(jobName);

            if (changed)
            {
                SetPending(jobName, true);
            }
        }

        Save(jobName);
        Wake();

        return true;
    }

    public bool Resume(string jobName)
    {
        lock (_gate)
        {
            if (!_registrations.Jobs.ContainsKey(jobName))
            {
                return false;
            }

            if (_paused.ContainsKey(jobName))
            {
                // lock order as in Pause: _gate, then the job's state gate. A paused start that restores
                // an immediate run comes either before the flag is read or after NextRunTime is written.
                _runner.WithStateGate(jobName, () => ResumeSchedule(jobName));
                SetPending(jobName, false);
            }
        }

        Save(jobName);
        Wake();

        return true;
    }

    public bool IsPaused(string jobName)
    {
        return _paused.ContainsKey(jobName);
    }

    /// <summary>
    /// Cancels the manual runs and rejects later triggers.
    /// </summary>
    internal void Stop()
    {
        _stopping.Cancel();
    }

    /// <summary>
    /// Gets the registered options store.
    /// </summary>
    internal ISchedulerOptionsStore? Store => _store?.Store;

    internal void LogStoreChangeFailed(Exception exception)
    {
        _logger?.StoreChangeFailed("*", exception);
    }

    /// <summary>
    /// Applies the stored paused flags before the scheduler's first pass.
    /// </summary>
    internal void ApplyStoredState()
    {
        // configuration is the only source with the default store.
        if (_store == null || _store.IsDefault)
        {
            return;
        }

        foreach (var name in JobNames())
        {
            CheckStored(name);
        }
    }

    /// <summary>
    /// Applies a change signalled by the store: retries unsaved pauses, applies changed paused flags to the others.
    /// </summary>
    internal void OnStoreChanged()
    {
        foreach (var name in JobNames())
        {
            if (_pending.ContainsKey(name))
            {
                Save(name, retry: true);
            }
            else
            {
                CheckStored(name);
            }
        }

        Wake();
    }

    /// <summary>
    /// Retries the failed saves that are due.
    /// </summary>
    internal void RetryPendingSaves()
    {
        var now = _timeProvider.GetUtcNow();

        foreach (var pending in _pending)
        {
            if (pending.Value.Failed && now - pending.Value.LastAttempt >= SaveRetryInterval)
            {
                Save(pending.Key, retry: true);
            }
        }
    }

    /// <summary>
    /// Gets the time until the next retry of a failed save, or <see langword="null"/> when none is due.
    /// </summary>
    internal TimeSpan? GetRetryDelay(DateTimeOffset now)
    {
        TimeSpan? delay = null;

        foreach (var pending in _pending)
        {
            var due = pending.Value.LastAttempt + SaveRetryInterval - now;

            if (pending.Value.Failed && (delay == null || due < delay))
            {
                delay = due;
            }
        }

        return delay;
    }

    /// <summary>
    /// Gets the version of the row whose schedule the job last took from the store.
    /// </summary>
    internal long GetAppliedScheduleVersion(string jobName)
    {
        if (_store == null)
        {
            return 0;
        }

        var entry = _store.For(jobName);

        lock (entry)
        {
            return entry.ScheduleVersion;
        }
    }

    /// <summary>
    /// Records the row returned by a write as the job's last applied row. Only for a job whose options came from a
    /// store other than the default one. A schedule write calls it under the publish gate, so that the records of
    /// concurrent edits are made in the order in which the edits are published.
    /// </summary>
    /// <param name="jobName">The name of the job.</param>
    /// <param name="row">The row returned by the write.</param>
    /// <param name="wroteSchedule">Whether the write changed the schedule columns.</param>
    /// <param name="versionBeforeSave">The applied schedule version before the write; a newer row that was
    /// applied during the write is kept.</param>
    /// <returns>What <see cref="ApplyWrite"/> has to do, or <see langword="null"/> when nothing is merged.</returns>
    internal WriteRecord? RecordWrite(string jobName, StoredJobOptions row, bool wroteSchedule, long? versionBeforeSave = null)
    {
        if (_store == null || _store.IsDefault || _registrations is not SchedulerRegistration registration
            || registration.IsExplicit(jobName))
        {
            return null;
        }

        var entry = _store.For(jobName);

        lock (entry)
        {
            var last = entry.LastRow;
            var previous = entry.ScheduleVersion;

            if (previous == 0 || last == null)
            {
                return null;
            }

            // a newer row was polled during the write; it stays the last row.
            if (row.Version < previous && previous > versionBeforeSave)
            {
                return null;
            }

            var applied = ConfigurationSchedulerOptionsStore.Copy(last);

            if (wroteSchedule)
            {
                applied.CronSchedule = row.CronSchedule;
                applied.CronTimeZone = row.CronTimeZone;
            }

            entry.LastRow = applied;

            // an older row, such as one seeded again by another instance, is ignored.
            if (row.Version < previous)
            {
                return null;
            }

            var jumped = row.Version > previous + 1;
            var reload = jumped
                || applied.CronSchedule != row.CronSchedule
                || applied.CronTimeZone != row.CronTimeZone
                || applied.CronJitterSeed != row.CronJitterSeed
                || applied.RunImmediately != row.RunImmediately
                || applied.OverlapPolicy != row.OverlapPolicy
                || applied.UseScopePerRun != row.UseScopePerRun;

            entry.ScheduleVersion = row.Version;

            return new WriteRecord(reload, jumped);
        }
    }

    /// <summary>
    /// Applies the columns of a written row that this instance did not write and does not have yet.
    /// </summary>
    internal void ApplyWrite(string jobName, StoredJobOptions row, bool wroteSchedule, WriteRecord record)
    {
        var entry = _store!.For(jobName);

        if (wroteSchedule)
        {
            lock (_gate)
            {
                if (!_pending.ContainsKey(jobName) && row.Version > entry.PausedVersion)
                {
                    ApplyPaused(jobName, row.IsPaused);
                    Observe(entry, row);
                }
            }
        }

        if (record.Reload)
        {
            (_registrations as SchedulerRegistration)?.ReloadFromStore(jobName);

            if (record.Jumped)
            {
                CheckStored(jobName);
            }
        }

        Wake();
    }

    private static void Observe(SchedulerOptionsStoreState.Entry entry, StoredJobOptions row)
    {
        if (row.Version > entry.PausedVersion)
        {
            entry.PausedVersion = row.Version;
            entry.PausedObserved = row.IsPaused;
        }
    }

    private IEnumerable<string> JobNames()
    {
        return _registrations is SchedulerRegistration registration
            ? registration.RegisteredJobs.Keys
            : _registrations.Jobs.Keys;
    }

    // a stored flag is applied only when it changed in a newer row, so other edits of the row do not pause or resume.
    private void CheckStored(string jobName)
    {
        try
        {
            var row = _store!.Store.Get(jobName);

            if (row == null)
            {
                return;
            }

            var entry = _store.For(jobName);

            lock (_gate)
            {
                if (_pending.ContainsKey(jobName) || row.Version <= entry.PausedVersion)
                {
                    return;
                }

                if (row.IsPaused != entry.PausedObserved)
                {
                    ApplyPaused(jobName, row.IsPaused);
                }

                Observe(entry, row);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _logger?.StoreChangeFailed(jobName, ex);
        }
    }

    // must be called while holding _gate; never saves.
    private void ApplyPaused(string jobName, bool paused)
    {
        if (paused)
        {
            if (_paused.TryAdd(jobName, true))
            {
                _runner.DropPendingOnPause(jobName);
            }
        }
        else if (_paused.ContainsKey(jobName))
        {
            _runner.WithStateGate(jobName, () => ResumeSchedule(jobName));
        }
    }

    // must be called while holding _gate.
    private void SetPending(string jobName, bool paused)
    {
        if (_store == null)
        {
            return;
        }

        // a save under way may write after the newer one, so its owner saves the newer value again.
        var saving = _pending.TryGetValue(jobName, out var previous) && previous.Saving;

        _pending[jobName] = new PendingPause(paused) { Saving = saving, Dirty = saving };
    }

    // calls the store without holding _gate.
    private void Save(string jobName, bool retry = false)
    {
        while (true)
        {
            PendingPause? pending;

            lock (_gate)
            {
                // one writer per job: the owner of a save under way picks up a newer value.
                if (!_pending.TryGetValue(jobName, out pending) || pending.Saving)
                {
                    return;
                }

                pending.Saving = true;
                pending.LastAttempt = _timeProvider.GetUtcNow();
            }

            StoredJobOptions? saved;

            try
            {
                var options = CreateRow(jobName, pending.Paused);
                saved = options == null ? null : _store!.Store.SavePaused(options);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                if (retry)
                {
                    _logger?.PauseSaveRetryFailed(jobName, ex);
                }
                else
                {
                    _logger?.PauseSaveFailed(jobName, ex);
                }

                lock (_gate)
                {
                    if (_pending.TryGetValue(jobName, out var current))
                    {
                        current.Saving = false;
                        current.Dirty = false;
                        current.Failed = true;
                        current.LastAttempt = pending.LastAttempt;
                    }
                }

                return;
            }

            lock (_gate)
            {
                if (!_pending.TryGetValue(jobName, out var current))
                {
                    return;
                }

                if (current != pending || current.Dirty)
                {
                    current.Saving = false;
                    current.Dirty = false;
                    continue;
                }

                _pending.TryRemove(jobName, out _);

                if (saved != null && !_store!.IsDefault)
                {
                    Observe(_store.For(jobName), saved);
                }
            }

            if (saved != null)
            {
                if (RecordWrite(jobName, saved, wroteSchedule: false) is { } record)
                {
                    ApplyWrite(jobName, saved, wroteSchedule: false, record);
                }
            }

            return;
        }
    }

    // null when there is neither a definition to insert nor a row to update.
    private StoredJobOptions? CreateRow(string jobName, bool paused)
    {
        var definition = (_registrations as SchedulerRegistration)?.Read(jobName).Definition;

        if (definition == null)
        {
            return _store!.Store.Get(jobName) == null ? null : new StoredJobOptions { JobName = jobName, IsPaused = paused };
        }

        return new StoredJobOptions
        {
            JobName = jobName,
            CronSchedule = definition.CronSchedule,
            CronTimeZone = definition.CronTimeZone,
            CronJitterSeed = definition.CronJitterSeed,
            RunImmediately = definition.RunImmediately,
            OverlapPolicy = definition.OverlapPolicy,
            UseScopePerRun = definition.UseScopePerRun,
            IsPaused = paused
        };
    }

    private void ResumeSchedule(string jobName)
    {
        // read again here: a reload may have replaced the wrapper.
        if (_registrations.Jobs.TryGetValue(jobName, out var wrapper) && !wrapper.IsImmediatePending)
        {
            // an immediate run that never started stays due; missed occurrences are not replayed.
            wrapper.NextRunTime = wrapper.Schedule.GetNextOccurrence(_timeProvider.GetUtcNow(), wrapper.TimeZoneInfo)
                ?? DateTimeOffset.MaxValue;
        }

        // removed after NextRunTime is set, so the loop never sees the old time.
        _paused.TryRemove(jobName, out _);
    }

    private void Wake()
    {
        (_registrations as SchedulerRegistration)?.Wake();
    }

    /// <summary>
    /// What is left to apply of a recorded write.
    /// </summary>
    internal sealed class WriteRecord
    {
        public WriteRecord(bool reload, bool jumped)
        {
            Reload = reload;
            Jumped = jumped;
        }

        public bool Reload { get; }

        public bool Jumped { get; }
    }

    private sealed class PendingPause
    {
        public PendingPause(bool paused)
        {
            Paused = paused;
        }

        public bool Paused { get; }

        public bool Saving { get; set; }

        public bool Dirty { get; set; }

        public bool Failed { get; set; }

        public DateTimeOffset LastAttempt { get; set; }
    }
}
