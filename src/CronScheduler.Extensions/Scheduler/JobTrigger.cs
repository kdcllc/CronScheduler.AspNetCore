namespace CronScheduler.Extensions.Scheduler;

/// <summary>
/// Specifies what caused a job run.
/// </summary>
public enum JobTrigger
{
    /// <summary>
    /// The run was caused by an occurrence of the CRON schedule.
    /// </summary>
    Cron = 0,

    /// <summary>
    /// The run was caused by <see cref="SchedulerOptions.RunImmediately"/>.
    /// </summary>
    Immediate = 1,

    /// <summary>
    /// The run was requested through <see cref="ISchedulerControl.TriggerAsync(string, System.Threading.CancellationToken)"/>.
    /// </summary>
    Manual = 2
}
