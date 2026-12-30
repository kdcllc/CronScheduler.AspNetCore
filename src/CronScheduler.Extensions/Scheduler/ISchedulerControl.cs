using System.Threading;
using System.Threading.Tasks;

namespace CronScheduler.Extensions.Scheduler;

/// <summary>
/// Controls registered jobs at runtime.
/// </summary>
public interface ISchedulerControl
{
    /// <summary>
    /// Queues a manual run of a job. The run honors the job's <see cref="OverlapPolicy"/>.
    /// </summary>
    /// <param name="jobName">The name of the job.</param>
    /// <param name="cancellationToken">The token that cancels the request.</param>
    /// <returns>
    /// <see langword="true"/> when the run was started or queued as the <see cref="OverlapPolicy.QueueOne"/> pending run;
    /// <see langword="false"/> for an unknown job, when the overlap policy drops the run
    /// (<see cref="OverlapPolicy.Skip"/> with a run active, or <see cref="OverlapPolicy.QueueOne"/> with the pending slot full)
    /// and when the host is stopping. A paused job can still be triggered manually.
    /// </returns>
    Task<bool> TriggerAsync(string jobName, CancellationToken cancellationToken = default);

    /// <summary>
    /// Pauses a job. A paused job can still be triggered manually.
    /// </summary>
    /// <param name="jobName">The name of the job.</param>
    /// <returns><see langword="true"/> for a known job; <see langword="false"/> for an unknown one.</returns>
    bool Pause(string jobName);

    /// <summary>
    /// Resumes a paused job.
    /// </summary>
    /// <param name="jobName">The name of the job.</param>
    /// <returns><see langword="true"/> for a known job; <see langword="false"/> for an unknown one.</returns>
    bool Resume(string jobName);

    /// <summary>
    /// Determines whether a job is paused.
    /// </summary>
    /// <param name="jobName">The name of the job.</param>
    /// <returns><see langword="true"/> when the job is paused.</returns>
    bool IsPaused(string jobName);
}
