using System;

namespace CronScheduler.Extensions.Monitoring;

/// <summary>
/// A record of a startup job execution.
/// </summary>
public sealed class StartupJobRecord
{
    /// <summary>
    /// Gets or sets the full type name (<see cref="Type.FullName"/>) of the startup job.
    /// </summary>
    public string JobType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the time the startup job started.
    /// </summary>
    public DateTimeOffset StartTime { get; set; }

    /// <summary>
    /// Gets or sets the duration, or <see langword="null"/> while it is in progress.
    /// </summary>
    public TimeSpan? Duration { get; set; }

    /// <summary>
    /// Gets or sets the status of the startup job.
    /// </summary>
    public JobRunStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the type name of the error, if the startup job failed.
    /// </summary>
    public string? ErrorType { get; set; }

    /// <summary>
    /// Gets or sets the message of the error, if the startup job failed.
    /// </summary>
    public string? ErrorMessage { get; set; }
}
