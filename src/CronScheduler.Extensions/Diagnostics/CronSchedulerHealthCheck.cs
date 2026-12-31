using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Monitoring;

using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace CronScheduler.Extensions.Diagnostics;

/// <summary>
/// Reports the jobs that fail repeatedly and the startup jobs that failed.
/// </summary>
public sealed class CronSchedulerHealthCheck : IHealthCheck
{
    private readonly ISchedulerMonitor _monitor;
    private readonly CronSchedulerHealthCheckOptions _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="CronSchedulerHealthCheck"/> class.
    /// </summary>
    /// <param name="monitor">The monitor of the scheduler.</param>
    /// <param name="options">The thresholds of the check.</param>
    public CronSchedulerHealthCheck(ISchedulerMonitor monitor, IOptions<CronSchedulerHealthCheckOptions> options)
    {
        _monitor = monitor ?? throw new ArgumentNullException(nameof(monitor));
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
    }

    /// <inheritdoc/>
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var threshold = Math.Min(_options.DegradedFailureThreshold, _options.UnhealthyFailureThreshold);

        var failing = _monitor.GetJobs()
            .Where(j => !(_options.IgnorePausedJobs && j.IsPaused) && j.ConsecutiveFailures >= threshold)
            .ToList();

        var failedStartupJobs = _options.FailedStartupJobIsDegraded
            ? _monitor.GetStartupJobs().Where(j => j.Status == JobRunStatus.Failed).Select(j => j.JobType).ToList()
            : new List<string>();

        var status = HealthStatus.Healthy;

        if (failing.Any(j => j.ConsecutiveFailures >= _options.UnhealthyFailureThreshold))
        {
            status = HealthStatus.Unhealthy;
        }
        else if (failing.Any(j => j.ConsecutiveFailures >= _options.DegradedFailureThreshold) || failedStartupJobs.Count > 0)
        {
            status = HealthStatus.Degraded;
        }

        var problems = new List<string>();

        if (failing.Count > 0)
        {
            problems.Add($"Failing jobs: {string.Join(", ", failing.Select(j => j.Name))}.");
        }

        if (failedStartupJobs.Count > 0)
        {
            problems.Add($"Failed startup jobs: {string.Join(", ", failedStartupJobs)}.");
        }

        var description = problems.Count > 0 ? string.Join(" ", problems) : "No job is failing.";
        var data = failing.ToDictionary(j => j.Name, j => (object)j.ConsecutiveFailures);

        return Task.FromResult(new HealthCheckResult(status, description, data: data));
    }
}
