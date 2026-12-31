using System;

using CronScheduler.Extensions.Scheduler;

namespace CronScheduler.Extensions.Monitoring;

/// <summary>
/// A record of a single job run.
/// </summary>
public sealed class JobRunRecord
{
    /// <summary>
    /// Gets or sets the identifier of the run.
    /// </summary>
    public string RunId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the name of the job.
    /// </summary>
    public string JobName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets what caused the run.
    /// </summary>
    public JobTrigger Trigger { get; set; }

    /// <summary>
    /// Gets or sets the time the run was scheduled for.
    /// </summary>
    public DateTimeOffset ScheduledTime { get; set; }

    /// <summary>
    /// Gets or sets the time the run started.
    /// </summary>
    public DateTimeOffset StartTime { get; set; }

    /// <summary>
    /// Gets or sets the time the run ended, or <see langword="null"/> while it is in progress.
    /// </summary>
    public DateTimeOffset? EndTime { get; set; }

    /// <summary>
    /// Gets or sets the duration of the run, or <see langword="null"/> while it is in progress.
    /// </summary>
    public TimeSpan? Duration { get; set; }

    /// <summary>
    /// Gets or sets the status of the run.
    /// </summary>
    public JobRunStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the type name of the error, if the run failed.
    /// </summary>
    public string? ErrorType { get; set; }

    /// <summary>
    /// Gets or sets the message of the error, if the run failed.
    /// </summary>
    public string? ErrorMessage { get; set; }

    /// <summary>
    /// Gets or sets the detail of the error. It is <see langword="null"/> when
    /// <see cref="SchedulerMonitorOptions.CaptureExceptionDetails"/> is <see langword="false"/>.
    /// </summary>
    public string? ErrorDetail { get; set; }
}
