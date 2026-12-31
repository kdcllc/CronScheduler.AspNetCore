namespace CronScheduler.Extensions.Monitoring;

/// <summary>
/// The status of a job run.
/// </summary>
public enum JobRunStatus
{
    /// <summary>
    /// The run is in progress.
    /// </summary>
    Running = 0,

    /// <summary>
    /// The run completed successfully.
    /// </summary>
    Succeeded = 1,

    /// <summary>
    /// The run failed with an error.
    /// </summary>
    Failed = 2,

    /// <summary>
    /// The run was canceled.
    /// </summary>
    Canceled = 3
}
