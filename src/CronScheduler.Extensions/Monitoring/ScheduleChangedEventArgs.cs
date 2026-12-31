using System;

namespace CronScheduler.Extensions.Monitoring;

/// <summary>
/// Data of the <see cref="IScheduleEditor.ScheduleChanged"/> event.
/// </summary>
public sealed class ScheduleChangedEventArgs : EventArgs
{
    /// <summary>
    /// Gets or sets the name of the job.
    /// </summary>
    public string JobName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the CRON schedule before the change.
    /// </summary>
    public string OldCronSchedule { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the CRON schedule after the change.
    /// </summary>
    public string NewCronSchedule { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the time-zone id before the change.
    /// </summary>
    public string OldCronTimeZone { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the time-zone id after the change.
    /// </summary>
    public string NewCronTimeZone { get; set; } = string.Empty;
}
