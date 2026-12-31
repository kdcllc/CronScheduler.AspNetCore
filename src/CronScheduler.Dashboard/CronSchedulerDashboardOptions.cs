namespace CronScheduler.Dashboard;

/// <summary>
/// The options of the CronScheduler dashboard.
/// </summary>
public sealed class CronSchedulerDashboardOptions
{
    /// <summary>
    /// Gets or sets the title shown by the dashboard.
    /// </summary>
    public string Title { get; set; } = "CronScheduler";

    /// <summary>
    /// Gets or sets a value indicating whether trigger, pause, resume and schedule changes are rejected.
    /// </summary>
    public bool ReadOnly { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether job schedules can be changed.
    /// </summary>
    public bool AllowScheduleEdits { get; set; } = true;

    /// <summary>
    /// Gets or sets how often the dashboard reloads its data, from 1 to 300 seconds.
    /// </summary>
    public int RefreshIntervalSeconds { get; set; } = 5;
}
