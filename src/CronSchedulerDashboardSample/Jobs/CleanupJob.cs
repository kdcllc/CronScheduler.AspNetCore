using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Scheduler;

using Microsoft.Extensions.Logging;

namespace CronSchedulerDashboardSample.Jobs;

/// <summary>
/// A nightly job in a named time zone that also runs once at startup.
/// </summary>
public sealed class CleanupJob : IScheduledJob
{
    private readonly ILogger<CleanupJob> _logger;

    public CleanupJob(ILogger<CleanupJob> logger)
    {
        _logger = logger;
    }

    public string Name => nameof(CleanupJob);

    public Task ExecuteAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("{jobName} removed the expired items.", Name);

        return Task.CompletedTask;
    }
}
