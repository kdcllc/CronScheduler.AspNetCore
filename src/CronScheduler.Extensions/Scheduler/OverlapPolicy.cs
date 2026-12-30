namespace CronScheduler.Extensions.Scheduler;

/// <summary>
/// Specifies what happens when a job becomes due while a previous run of it is still active.
/// </summary>
public enum OverlapPolicy
{
    /// <summary>
    /// Drops a due occurrence while a run is active. This is the default.
    /// </summary>
    Skip = 0,

    /// <summary>
    /// Starts concurrent runs. This is the 4.x behavior.
    /// </summary>
    Allow = 1,

    /// <summary>
    /// Keeps at most one pending run and starts it when the active run ends.
    /// </summary>
    QueueOne = 2
}
