using CronScheduler.Extensions.Scheduler;

namespace CronScheduler.Extensions.Storage;

/// <summary>
/// The row that an <see cref="ISchedulerOptionsStore"/> saves for a job.
/// The defaults of the shared members match <see cref="SchedulerOptions"/>.
/// </summary>
public sealed class StoredJobOptions
{
    /// <summary>
    /// Gets or sets the name of the job. It identifies the row.
    /// </summary>
    public string JobName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the CRON schedule. See <see cref="SchedulerOptions.CronSchedule"/>.
    /// </summary>
    public string CronSchedule { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the time zone of the schedule; null is the local time zone.
    /// See <see cref="SchedulerOptions.CronTimeZone"/>.
    /// </summary>
    public string? CronTimeZone { get; set; }

    /// <summary>
    /// Gets or sets the schedule jitter seed. See <see cref="SchedulerOptions.CronJitterSeed"/>.
    /// </summary>
    public int? CronJitterSeed { get; set; }

    /// <summary>
    /// Gets or sets whether the job runs immediately. See <see cref="SchedulerOptions.RunImmediately"/>.
    /// </summary>
    public bool RunImmediately { get; set; }

    /// <summary>
    /// Gets or sets the overlap policy. See <see cref="SchedulerOptions.OverlapPolicy"/>.
    /// </summary>
    public OverlapPolicy OverlapPolicy { get; set; } = OverlapPolicy.Skip;

    /// <summary>
    /// Gets or sets whether each run gets its own dependency injection scope.
    /// See <see cref="SchedulerOptions.UseScopePerRun"/>.
    /// </summary>
    public bool UseScopePerRun { get; set; } = true;

    /// <summary>
    /// Gets or sets whether the job is paused.
    /// </summary>
    public bool IsPaused { get; set; }

    /// <summary>
    /// Gets or sets the version of the row, used for optimistic concurrency.
    /// The store assigns it; callers do not set it.
    /// </summary>
    public long Version { get; set; }
}
