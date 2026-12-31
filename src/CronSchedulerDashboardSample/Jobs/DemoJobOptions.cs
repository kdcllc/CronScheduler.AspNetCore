using CronScheduler.Extensions.Scheduler;

namespace CronSchedulerDashboardSample.Jobs;

/// <summary>
/// The options of the demo jobs. A job registered with <see cref="SchedulerOptions"/> itself as its options type
/// overflows the stack while the options are built, so derive a type, as for jobs with their own settings.
/// </summary>
public sealed class DemoJobOptions : SchedulerOptions
{
}
