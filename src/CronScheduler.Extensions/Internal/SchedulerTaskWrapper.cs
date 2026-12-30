using System;

using Cronos;

using CronScheduler.Extensions.Scheduler;

namespace CronScheduler.Extensions.Internal;

/// <summary>
/// The schedule state of a registered job.
/// </summary>
public sealed class SchedulerTaskWrapper
{
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="SchedulerTaskWrapper"/> class.
    /// </summary>
    /// <param name="cronExpression"></param>
    /// <param name="scheduledJob"></param>
    /// <param name="nextRunTime"></param>
    /// <param name="timeZoneInfo"></param>
    public SchedulerTaskWrapper(
        CronExpression cronExpression,
        IScheduledJob scheduledJob,
        DateTimeOffset nextRunTime,
        TimeZoneInfo timeZoneInfo)
        : this(cronExpression, scheduledJob, nextRunTime, timeZoneInfo, TimeProvider.System)
    {
    }

    internal SchedulerTaskWrapper(
        CronExpression cronExpression,
        IScheduledJob scheduledJob,
        DateTimeOffset nextRunTime,
        TimeZoneInfo timeZoneInfo,
        TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
        Schedule = cronExpression;
        ScheduledJob = scheduledJob;
        NextRunTime = nextRunTime;
        TimeZoneInfo = timeZoneInfo;
    }

    public CronExpression Schedule { get; set; }

    /// <summary>
    /// Gets or sets the scheduled job.
    /// </summary>
    /// <remarks>
    /// Changed in 5.0: for a job registered with <c>AddJob</c> this is not an instance of the job type.
    /// It is a scheduler-owned <see cref="IScheduledJob"/> with the registered name, which builds the job
    /// per run (or once, when <see cref="SchedulerOptions.UseScopePerRun"/> is off) when executed.
    /// Jobs passed as instances are returned as-is.
    /// </remarks>
    public IScheduledJob ScheduledJob { get; set; }

    public DateTimeOffset LastRunTime { get; set; }

    public DateTimeOffset NextRunTime { get; set; }

    public TimeZoneInfo TimeZoneInfo { get; set; }

    /// <summary>
    /// Gets or sets what happens when the job becomes due while a run is active.
    /// </summary>
    internal OverlapPolicy OverlapPolicy { get; set; } = OverlapPolicy.Skip;

    /// <summary>
    /// Gets or sets whether the next run is caused by <see cref="SchedulerOptions.RunImmediately"/>.
    /// </summary>
    internal bool IsImmediatePending { get; set; }

    /// <summary>
    /// Gets the most recent occurrence before the specified instant.
    /// </summary>
    /// <param name="from">The instant from which to search backward.</param>
    /// <param name="inclusive">Whether an occurrence exactly at <paramref name="from"/> should be returned.</param>
    /// <returns>The previous occurrence in the scheduler's configured time zone, or <see langword="null"/> when none exists.</returns>
    public DateTimeOffset? GetPreviousOccurrence(DateTimeOffset from, bool inclusive = false)
    {
        return Schedule.GetPreviousOccurrence(from, TimeZoneInfo, inclusive);
    }

    /// <summary>
    /// Moves to the next occurrence after the later of <see cref="NextRunTime"/> and the current time,
    /// so missed occurrences are not replayed.
    /// </summary>
    public void Increment()
    {
        var now = _timeProvider.GetUtcNow();
        var from = NextRunTime > now ? NextRunTime : now;

        LastRunTime = NextRunTime;

        // MaxValue is never due: the expression has no occurrence left.
        NextRunTime = Schedule.GetNextOccurrence(from, TimeZoneInfo) ?? DateTimeOffset.MaxValue;
    }

    public bool ShouldRun(DateTimeOffset currentTime)
    {
        return NextRunTime <= currentTime && LastRunTime != NextRunTime;
    }
}
