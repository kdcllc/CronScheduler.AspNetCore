using System;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Scheduler;

using Microsoft.Extensions.Logging;

namespace CronSchedulerDashboardSample.Jobs;

/// <summary>
/// A slow job, so the dashboard can show a running job and, with QueueOne, a pending run.
/// </summary>
public sealed class ReportJob : IScheduledJob
{
    private static readonly TimeSpan Duration = TimeSpan.FromSeconds(20);

    private readonly ILogger<ReportJob> _logger;

    public ReportJob(ILogger<ReportJob> logger)
    {
        _logger = logger;
    }

    public string Name => nameof(ReportJob);

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("{jobName} is building the report.", Name);

        await Task.Delay(Duration, cancellationToken);

        _logger.LogInformation("{jobName} finished the report.", Name);
    }
}
