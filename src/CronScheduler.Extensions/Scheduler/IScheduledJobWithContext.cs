using System.Threading;
using System.Threading.Tasks;

namespace CronScheduler.Extensions.Scheduler;

/// <summary>
/// A scheduled job that receives details about each run.
/// The scheduler calls <see cref="ExecuteAsync(JobExecutionContext, CancellationToken)"/> instead of
/// <see cref="IScheduledJob.ExecuteAsync(CancellationToken)"/> when a job implements this interface.
/// </summary>
public interface IScheduledJobWithContext : IScheduledJob
{
    /// <summary>
    /// Executes a run of the job. The scheduler calls this overload instead of
    /// <see cref="IScheduledJob.ExecuteAsync(CancellationToken)"/>.
    /// </summary>
    /// <param name="context">The details of the run.</param>
    /// <param name="cancellationToken">The token that signals the run should stop.</param>
    /// <returns>A task that represents the run.</returns>
    Task ExecuteAsync(JobExecutionContext context, CancellationToken cancellationToken);
}
