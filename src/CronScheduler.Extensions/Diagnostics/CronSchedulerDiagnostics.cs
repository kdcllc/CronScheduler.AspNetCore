namespace CronScheduler.Extensions.Diagnostics;

/// <summary>
/// The names used by the scheduler's traces and metrics.
/// </summary>
public static class CronSchedulerDiagnostics
{
    /// <summary>
    /// The name of the activity source.
    /// </summary>
    public const string ActivitySourceName = "CronScheduler";

    /// <summary>
    /// The name of the meter.
    /// </summary>
    public const string MeterName = "CronScheduler";

    /// <summary>
    /// The metric name for the duration of job runs.
    /// </summary>
    public const string JobDuration = "cronscheduler.job.duration";

    /// <summary>
    /// The metric name for the number of active job runs.
    /// </summary>
    public const string JobActive = "cronscheduler.job.active";

    /// <summary>
    /// The metric name for the delay between the scheduled and actual start of a run.
    /// </summary>
    public const string JobStartDelay = "cronscheduler.job.start_delay";

    /// <summary>
    /// The metric name for the number of skipped job runs.
    /// </summary>
    public const string JobSkipped = "cronscheduler.job.skipped";

    /// <summary>
    /// The attribute name that holds the job name.
    /// </summary>
    public const string JobNameTag = "cronscheduler.job.name";

    /// <summary>
    /// The attribute name that holds the job trigger.
    /// </summary>
    public const string JobTriggerTag = "cronscheduler.job.trigger";
}
