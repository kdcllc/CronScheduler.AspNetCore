using System;

using CronScheduler.Extensions.Scheduler;

namespace CronScheduler.Extensions.Monitoring;

/// <summary>
/// A point-in-time view of a registered job. Each instance is a fresh copy.
/// </summary>
public sealed class JobSnapshot
{
    /// <summary>
    /// Gets or sets the name of the job.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the full type name of the job.
    /// </summary>
    public string JobType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the CRON schedule of the job.
    /// </summary>
    public string CronSchedule { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the resolved time-zone id of the schedule.
    /// </summary>
    public string CronTimeZone { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets what happens when the job becomes due while a previous run is active.
    /// Default value is <see cref="Scheduler.OverlapPolicy.Skip"/>.
    /// </summary>
    public OverlapPolicy OverlapPolicy { get; set; } = OverlapPolicy.Skip;

    /// <summary>
    /// Gets or sets a value indicating whether the job is run immediately on start.
    /// </summary>
    public bool RunImmediately { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether each run gets its own dependency injection scope. Default value is true.
    /// </summary>
    public bool UseScopePerRun { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the job is paused.
    /// </summary>
    public bool IsPaused { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a run of the job is active.
    /// </summary>
    public bool IsRunning { get; set; }

    /// <summary>
    /// Gets or sets the number of active runs.
    /// </summary>
    public int ActiveRunCount { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a run is queued behind an active one.
    /// </summary>
    public bool HasPendingRun { get; set; }

    /// <summary>
    /// Gets or sets the time of the last run, or <see langword="null"/> when the job has not run.
    /// </summary>
    public DateTimeOffset? LastRunTime { get; set; }

    /// <summary>
    /// Gets or sets the time of the next scheduled run, or <see langword="null"/> when there is none.
    /// </summary>
    public DateTimeOffset? NextRunTime { get; set; }

    /// <summary>
    /// Gets or sets the record of the last run, or <see langword="null"/> when there is none.
    /// </summary>
    public JobRunRecord? LastRun { get; set; }

    /// <summary>
    /// Gets or sets the number of failed runs in a row.
    /// </summary>
    public int ConsecutiveFailures { get; set; }

    /// <summary>
    /// Gets or sets the total number of runs.
    /// </summary>
    public long TotalRuns { get; set; }

    /// <summary>
    /// Gets or sets the total number of failed runs.
    /// </summary>
    public long TotalFailures { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the schedule was changed through <see cref="IScheduleEditor"/>.
    /// </summary>
    public bool ScheduleOverridden { get; set; }
}
