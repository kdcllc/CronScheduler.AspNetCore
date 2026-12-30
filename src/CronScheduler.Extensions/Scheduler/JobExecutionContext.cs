using System;

namespace CronScheduler.Extensions.Scheduler;

/// <summary>
/// Describes a single run of a scheduled job.
/// </summary>
public sealed class JobExecutionContext
{
    /// <summary>
    /// Initializes a new instance of the <see cref="JobExecutionContext"/> class.
    /// </summary>
    /// <param name="jobName">The name of the job.</param>
    /// <param name="runId">The identifier of this run.</param>
    /// <param name="trigger">What caused the run.</param>
    /// <param name="scheduledTime">The time the run was due.</param>
    /// <param name="startTime">The time the run started.</param>
    /// <param name="services">The service provider for the run.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="jobName"/>, <paramref name="runId"/> or <paramref name="services"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="jobName"/> or <paramref name="runId"/> is empty.</exception>
    public JobExecutionContext(
        string jobName,
        string runId,
        JobTrigger trigger,
        DateTimeOffset scheduledTime,
        DateTimeOffset startTime,
        IServiceProvider services)
    {
        if (jobName is null)
        {
            throw new ArgumentNullException(nameof(jobName));
        }

        if (jobName.Length == 0)
        {
            throw new ArgumentException("The job name cannot be empty.", nameof(jobName));
        }

        if (runId is null)
        {
            throw new ArgumentNullException(nameof(runId));
        }

        if (runId.Length == 0)
        {
            throw new ArgumentException("The run id cannot be empty.", nameof(runId));
        }

        JobName = jobName;
        RunId = runId;
        Trigger = trigger;
        ScheduledTime = scheduledTime;
        StartTime = startTime;
        Services = services ?? throw new ArgumentNullException(nameof(services));
    }

    /// <summary>
    /// Gets the name of the job.
    /// </summary>
    public string JobName { get; }

    /// <summary>
    /// Gets the identifier of this run.
    /// </summary>
    public string RunId { get; }

    /// <summary>
    /// Gets what caused the run.
    /// </summary>
    public JobTrigger Trigger { get; }

    /// <summary>
    /// Gets the time the run was due.
    /// </summary>
    public DateTimeOffset ScheduledTime { get; }

    /// <summary>
    /// Gets the time the run started.
    /// </summary>
    public DateTimeOffset StartTime { get; }

    /// <summary>
    /// Gets the service provider for the run: the run's scoped provider,
    /// or the root provider when scoping is off (<see cref="SchedulerOptions.UseScopePerRun"/>).
    /// </summary>
    public IServiceProvider Services { get; }
}
