using System;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CronScheduler.Extensions.BackgroundTask;

public class QueuedHostedService : BackgroundService
{
    private readonly ILogger<QueuedHostedService> _logger;
    private readonly BackgroundTaskContext _context;

    private readonly QueuedHostedServiceOptions _options;

    public QueuedHostedService(
        IBackgroundTaskQueue taskQueued,
        ILoggerFactory loggerFactory,
        BackgroundTaskContext context,
        IHostApplicationLifetime applicationLifetime,
        IOptionsMonitor<QueuedHostedServiceOptions> options)
    {
        TaskQueued = taskQueued;
        _logger = loggerFactory.CreateLogger<QueuedHostedService>();
        _context = context;
        _options = options.CurrentValue;
    }

    public IBackgroundTaskQueue TaskQueued { get; }

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.ServiceStarting(nameof(QueuedHostedService));

        return base.StartAsync(cancellationToken);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.ServiceStopping(nameof(QueuedHostedService));

        // must run before base.StopAsync, which cancels the token of the running work items.
        if (_options.EnableApplicationOnStopWait)
        {
            await WaitForOutstandingTasksAsync(cancellationToken).ConfigureAwait(false);
        }

        await base.StopAsync(cancellationToken).ConfigureAwait(false);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var (workItem, workItemName, onException) = await TaskQueued.DequeueAsync(stoppingToken).ConfigureAwait(false);

            try
            {
                await workItem(stoppingToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                var message = $"{nameof(QueuedHostedService)} encountered error while executing {workItemName} task.";

                try
                {
                    onException?.Invoke(new Exception(message, ex));
                }
                catch (Exception callbackException) when (callbackException is not OutOfMemoryException)
                {
                    _logger.WorkItemExceptionHandlerFailed(nameof(QueuedHostedService), workItemName, callbackException);
                }

                _logger.WorkItemFailed(nameof(QueuedHostedService), workItemName ?? string.Empty, ex);
            }
            finally
            {
                _context.MarkAsComplete();
            }
        }
    }

    private async Task WaitForOutstandingTasksAsync(CancellationToken cancellationToken)
    {
        _logger.ServiceEntered(nameof(QueuedHostedService), nameof(StopAsync));

        // the option is only the logging interval; fall back to the default when it is not a positive value.
        var interval = _options.ApplicationOnStopWaitTimeout > TimeSpan.Zero
            ? _options.ApplicationOnStopWaitTimeout
            : TimeSpan.FromSeconds(10);

        // Task.Delay throws for anything longer than int.MaxValue milliseconds.
        var maxInterval = TimeSpan.FromMilliseconds(int.MaxValue);
        if (interval > maxInterval)
        {
            interval = maxInterval;
        }

        while (!_context.IsComplete)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                _logger.StopWaitTimedOut(nameof(QueuedHostedService), _context.Count);
                return;
            }

            _logger.WaitingForTasks(nameof(QueuedHostedService), interval.TotalSeconds, _context.Count);

            using var delayCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            await Task.WhenAny(_context.WaitForAllCompleteAsync(), Task.Delay(interval, delayCancellation.Token))
                .ConfigureAwait(false);
            delayCancellation.Cancel();
        }
    }
}
