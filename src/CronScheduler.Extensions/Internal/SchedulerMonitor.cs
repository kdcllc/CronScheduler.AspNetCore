using System;
using System.Collections.Generic;
using System.Linq;

using Cronos;

using CronScheduler.Extensions.Monitoring;
using CronScheduler.Extensions.Scheduler;

namespace CronScheduler.Extensions.Internal;

/// <summary>
/// The <see cref="ISchedulerMonitor"/> of the scheduler. It takes one lock at a time.
/// </summary>
internal sealed class SchedulerMonitor : ISchedulerMonitor
{
    private const int MaxOccurrences = 100;

    private readonly ISchedulerRegistration _registrations;
    private readonly JobRunner _runner;
    private readonly ISchedulerControl _control;
    private readonly RunHistoryStore _history;
    private readonly StartupJobHistory _startupJobs;
    private readonly TimeProvider _timeProvider;
    private readonly JobDescriptor[] _descriptors;

    public SchedulerMonitor(
        ISchedulerRegistration registrations,
        JobRunner runner,
        ISchedulerControl control,
        RunHistoryStore history,
        StartupJobHistory startupJobs,
        TimeProvider timeProvider,
        IEnumerable<JobDescriptor> descriptors)
    {
        _registrations = registrations;
        _runner = runner;
        _control = control;
        _history = history;
        _startupJobs = startupJobs;
        _timeProvider = timeProvider;
        _descriptors = descriptors.ToArray();
    }

    /// <summary>
    /// Gets the occurrences after <paramref name="from"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is outside 1 to 100.</exception>
    internal static IReadOnlyList<DateTimeOffset> GetOccurrences(CronExpression schedule, TimeZoneInfo timeZone, DateTimeOffset from, int count)
    {
        var occurrences = new List<DateTimeOffset>(count);
        var next = schedule.GetNextOccurrence(from, timeZone);

        while (next != null && occurrences.Count < count)
        {
            occurrences.Add(next.Value);
            next = schedule.GetNextOccurrence(next.Value, timeZone);
        }

        return occurrences;
    }

    internal static void ThrowIfCountOutOfRange(int count, string parameterName)
    {
        if (count < 1 || count > MaxOccurrences)
        {
            throw new ArgumentOutOfRangeException(parameterName, count, "The value must be from 1 to 100.");
        }
    }

    public IReadOnlyList<JobSnapshot> GetJobs()
    {
        var names = new SortedSet<string>(_registrations.Jobs.Keys, StringComparer.Ordinal);

        if (_registrations is SchedulerRegistration registration)
        {
            names.UnionWith(registration.RegisteredJobs.Keys);
        }

        // a job removed since its name was read has no snapshot.
        return names.Select(GetJob).Where(s => s != null).Select(s => s!).ToArray();
    }

    public JobSnapshot? GetJob(string jobName)
    {
        if (jobName == null)
        {
            return null;
        }

        SchedulerTaskWrapper? wrapper;
        JobDefinition? definition = null;
        IScheduledJob? job = null;

        if (_registrations is SchedulerRegistration registration)
        {
            if (!registration.RegisteredJobs.TryGetValue(jobName, out job))
            {
                return null;
            }

            (wrapper, definition) = registration.Read(jobName);
        }
        else if (_registrations.Jobs.TryGetValue(jobName, out wrapper))
        {
            job = wrapper.ScheduledJob;
        }
        else
        {
            return null;
        }

        job = wrapper?.ScheduledJob ?? job;
        var (activeRuns, hasPendingRun) = _runner.GetActivity(jobName);

        var snapshot = new JobSnapshot
        {
            Name = jobName,
            JobType = GetJobType(job),
            CronSchedule = definition?.CronSchedule ?? wrapper?.Schedule.ToString() ?? string.Empty,
            CronTimeZone = wrapper?.TimeZoneInfo.Id ?? definition?.CronTimeZone ?? string.Empty,
            OverlapPolicy = wrapper?.OverlapPolicy ?? definition?.OverlapPolicy ?? OverlapPolicy.Skip,
            RunImmediately = definition?.RunImmediately ?? false,
            UseScopePerRun = definition?.UseScopePerRun ?? true,
            ScheduleOverridden = definition?.ScheduleOverridden ?? false,
            IsPaused = _control.IsPaused(jobName),
            IsRunning = activeRuns > 0,
            ActiveRunCount = activeRuns,
            HasPendingRun = hasPendingRun,
            NextRunTime = wrapper == null || wrapper.NextRunTime == DateTimeOffset.MaxValue ? null : wrapper.NextRunTime
        };

        _history.Fill(snapshot);

        return snapshot;
    }

    public IReadOnlyList<JobRunRecord> GetRuns(string jobName)
    {
        return jobName == null ? Array.Empty<JobRunRecord>() : _history.GetRuns(jobName);
    }

    public IReadOnlyList<DateTimeOffset> GetNextOccurrences(string jobName, int count)
    {
        ThrowIfCountOutOfRange(count, nameof(count));

        if (jobName == null || !_registrations.Jobs.TryGetValue(jobName, out var wrapper))
        {
            return Array.Empty<DateTimeOffset>();
        }

        return GetOccurrences(wrapper.Schedule, wrapper.TimeZoneInfo, _timeProvider.GetUtcNow(), count);
    }

    public IReadOnlyList<StartupJobRecord> GetStartupJobs()
    {
        return _startupJobs.GetRecords();
    }

    private string GetJobType(IScheduledJob job)
    {
        // the last descriptor of a name is the one that is scheduled.
        var type = job is DescriptorJob
            ? _descriptors.LastOrDefault(d => d.Name == job.Name)?.ImplementationType ?? job.GetType()
            : job.GetType();

        return type.FullName ?? type.Name;
    }
}
