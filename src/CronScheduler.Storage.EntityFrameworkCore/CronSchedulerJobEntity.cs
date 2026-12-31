using System;

using CronScheduler.Extensions.Scheduler;

namespace CronScheduler.Storage.EntityFrameworkCore;

/// <summary>
/// The database row of a scheduled job. Map it with <c>ApplyCronSchedulerStore</c>.
/// </summary>
public class CronSchedulerJobEntity
{
    /// <summary>
    /// Gets or sets the name of the job. It is the key of the row.
    /// </summary>
    public string JobName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the CRON schedule.
    /// </summary>
    public string CronSchedule { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the time zone of the schedule; null is the local time zone.
    /// </summary>
    public string? CronTimeZone { get; set; }

    /// <summary>
    /// Gets or sets the schedule jitter seed.
    /// </summary>
    public int? CronJitterSeed { get; set; }

    /// <summary>
    /// Gets or sets whether the job runs immediately.
    /// </summary>
    public bool RunImmediately { get; set; }

    /// <summary>
    /// Gets or sets the overlap policy. It is stored as a string.
    /// </summary>
    public OverlapPolicy OverlapPolicy { get; set; }

    /// <summary>
    /// Gets or sets whether each run gets its own dependency injection scope.
    /// </summary>
    public bool UseScopePerRun { get; set; }

    /// <summary>
    /// Gets or sets whether the job is paused.
    /// </summary>
    public bool IsPaused { get; set; }

    /// <summary>
    /// Gets or sets the concurrency token of the row: <c>1</c> on insert, increased by every write.
    /// A row edited by hand must increase it, otherwise the edit is ignored.
    /// </summary>
    public long Version { get; set; }

    /// <summary>
    /// Gets or sets when the store last wrote the row, in UTC. It is informational only.
    /// </summary>
    public DateTime UpdatedAtUtc { get; set; }
}
