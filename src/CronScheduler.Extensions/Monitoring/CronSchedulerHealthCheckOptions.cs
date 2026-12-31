namespace CronScheduler.Extensions.Monitoring;

/// <summary>
/// Options of the CronScheduler health check.
/// </summary>
public sealed class CronSchedulerHealthCheckOptions
{
    /// <summary>
    /// Gets or sets the number of consecutive failures that reports a degraded state. Default value is 1.
    /// </summary>
    public int DegradedFailureThreshold { get; set; } = 1;

    /// <summary>
    /// Gets or sets the number of consecutive failures that reports an unhealthy state. Default value is 3.
    /// </summary>
    public int UnhealthyFailureThreshold { get; set; } = 3;

    /// <summary>
    /// Gets or sets a value indicating whether paused jobs are ignored. Default value is true.
    /// </summary>
    public bool IgnorePausedJobs { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether a failed startup job reports a degraded state. Default value is true.
    /// </summary>
    public bool FailedStartupJobIsDegraded { get; set; } = true;
}
