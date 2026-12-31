using System;
using System.Collections.Generic;

namespace CronScheduler.Extensions.Monitoring;

/// <summary>
/// Reads the state of the registered jobs.
/// </summary>
public interface ISchedulerMonitor
{
    /// <summary>
    /// Gets every registered job, ordered by name with <see cref="StringComparer.Ordinal"/>.
    /// </summary>
    /// <returns>The snapshots of the jobs.</returns>
    IReadOnlyList<JobSnapshot> GetJobs();

    /// <summary>
    /// Gets a job by name.
    /// </summary>
    /// <param name="jobName">The name of the job.</param>
    /// <returns>The snapshot of the job; <see langword="null"/> for an unknown job. A null name is treated as unknown.</returns>
    JobSnapshot? GetJob(string jobName);

    /// <summary>
    /// Gets the runs of a job, newest first, including runs still in progress.
    /// </summary>
    /// <param name="jobName">The name of the job.</param>
    /// <returns>The run records; empty for an unknown job. A null name is treated as unknown.</returns>
    IReadOnlyList<JobRunRecord> GetRuns(string jobName);

    /// <summary>
    /// Gets the next occurrences of the schedule of a job.
    /// </summary>
    /// <param name="jobName">The name of the job.</param>
    /// <param name="count">The number of occurrences, from 1 to 100.</param>
    /// <returns>The occurrences; empty for an unknown job or a schedule with no future occurrence. A null name is treated as unknown.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is outside 1 to 100.</exception>
    IReadOnlyList<DateTimeOffset> GetNextOccurrences(string jobName, int count);

    /// <summary>
    /// Gets the startup jobs, in execution order.
    /// </summary>
    /// <returns>The startup job records.</returns>
    IReadOnlyList<StartupJobRecord> GetStartupJobs();
}
