using System;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.StartupInitializer;

namespace CronSchedulerDashboardSample.Jobs;

/// <summary>
/// A startup job that fails; added when <c>Demo:FailStartupJob</c> is <see langword="true"/>.
/// </summary>
public sealed class FailingStartupJob : IStartupJob
{
    public Task ExecuteAsync(CancellationToken cancellationToken = default)
    {
        throw new InvalidOperationException("Simulated failure of a startup job.");
    }
}
