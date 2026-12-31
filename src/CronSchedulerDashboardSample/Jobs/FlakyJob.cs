using System;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Scheduler;

using Microsoft.Extensions.Logging;

namespace CronSchedulerDashboardSample.Jobs;

/// <summary>
/// Fails on every second run, so the dashboard can show failures and recoveries.
/// </summary>
public sealed class FlakyJob : IScheduledJob
{
    private readonly FlakyJobState _state;
    private readonly ILogger<FlakyJob> _logger;

    public FlakyJob(FlakyJobState state, ILogger<FlakyJob> logger)
    {
        _state = state;
        _logger = logger;
    }

    public string Name => nameof(FlakyJob);

    public Task ExecuteAsync(CancellationToken cancellationToken)
    {
        var run = _state.NextRun();

        if (run % 2 == 0)
        {
            throw new InvalidOperationException($"Simulated failure on run {run}.");
        }

        _logger.LogInformation("{jobName} run {run} succeeded.", Name, run);

        return Task.CompletedTask;
    }
}
