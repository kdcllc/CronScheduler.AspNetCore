using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Scheduler;

using Microsoft.Extensions.Logging;

namespace CronSchedulerDashboardSample.Jobs;

/// <summary>
/// A quick job that always succeeds.
/// </summary>
public sealed class HeartbeatJob : IScheduledJob
{
    private readonly ILogger<HeartbeatJob> _logger;

    public HeartbeatJob(ILogger<HeartbeatJob> logger)
    {
        _logger = logger;
    }

    public string Name => nameof(HeartbeatJob);

    public Task ExecuteAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("{jobName} is alive.", Name);

        return Task.CompletedTask;
    }
}
