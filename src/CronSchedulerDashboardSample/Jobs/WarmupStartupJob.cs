using System;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.StartupInitializer;

namespace CronSchedulerDashboardSample.Jobs;

/// <summary>
/// A startup job that succeeds.
/// </summary>
public sealed class WarmupStartupJob : IStartupJob
{
    public Task ExecuteAsync(CancellationToken cancellationToken = default)
    {
        return Task.Delay(TimeSpan.FromMilliseconds(200), cancellationToken);
    }
}
