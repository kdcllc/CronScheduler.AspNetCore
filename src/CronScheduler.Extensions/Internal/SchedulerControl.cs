using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Scheduler;

namespace CronScheduler.Extensions.Internal;

/// <summary>
/// The <see cref="ISchedulerControl"/> of the scheduler. The paused state is kept in memory by job name,
/// so it survives an options reload. A paused job can still be triggered manually.
/// </summary>
internal sealed class SchedulerControl : ISchedulerControl
{
    private readonly ConcurrentDictionary<string, bool> _paused = new ConcurrentDictionary<string, bool>();
    private readonly CancellationTokenSource _stopping = new CancellationTokenSource();
    private readonly object _gate = new object();
    private readonly ISchedulerRegistration _registrations;
    private readonly JobRunner _runner;
    private readonly TimeProvider _timeProvider;

    public SchedulerControl(
        ISchedulerRegistration registrations,
        JobRunner runner,
        TimeProvider? timeProvider = null)
    {
        _registrations = registrations ?? throw new ArgumentNullException(nameof(registrations));
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _timeProvider = timeProvider ?? TimeProvider.System;

        _runner.IsPaused = IsPaused;

        if (registrations is SchedulerRegistration registration)
        {
            registration.Removed += name => _paused.TryRemove(name, out _);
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

            _paused[jobName] = true;

            // a Remove that ran in between has already cleared the paused state, so don't leave a stale entry.
            if (!_registrations.Jobs.ContainsKey(jobName))
            {
                _paused.TryRemove(jobName, out _);

                return false;
            }

            // inside the gate, so a concurrent Resume cannot come between the two.
            _runner.DropPendingOnPause(jobName);
        }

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
            }
        }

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
}
