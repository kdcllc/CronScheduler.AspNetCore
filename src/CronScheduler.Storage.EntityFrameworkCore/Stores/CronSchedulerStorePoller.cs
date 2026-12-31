using System;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Storage;

using Microsoft.Extensions.Hosting;

namespace CronScheduler.Storage.EntityFrameworkCore.Stores;

/// <summary>
/// Polls the database of the registered store. It does nothing when another store replaced it.
/// </summary>
internal sealed class CronSchedulerStorePoller : BackgroundService
{
    // the longest delay that Task.Delay accepts.
    private static readonly TimeSpan MaxDelay = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

    private readonly EntityFrameworkCoreSchedulerOptionsStore? _store;
    private readonly TimeProvider _timeProvider;

    public CronSchedulerStorePoller(ISchedulerOptionsStore store, TimeProvider timeProvider)
    {
        _store = store as EntityFrameworkCoreSchedulerOptionsStore;
        _timeProvider = timeProvider;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_store == null || _store.Options.PollInterval == Timeout.InfiniteTimeSpan)
        {
            return;
        }

        var interval = _store.Options.PollInterval < MaxDelay ? _store.Options.PollInterval : MaxDelay;

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await Task.Delay(interval, _timeProvider, stoppingToken).ConfigureAwait(false);
                await _store.PollAsync(stoppingToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && stoppingToken.IsCancellationRequested)
        {
            // the host is stopping.
        }
    }
}
