using System;

using CronScheduler.Extensions.BackgroundTask;

using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

public static class BackgroundQueuedServiceCollectionExtensions
{
    /// <summary>
    /// Adds Background Queued Hosted service.
    /// </summary>
    /// <param name="services">The instance of <see cref="IServiceCollection"/>.</param>
    /// <param name="applicationOnStopWaitForTasksToComplete">The flag to enable or disable wait for the background queued tasks to complete before application shutdowns. Default is false.</param>
    /// <param name="applicationOnStopTimeoutWait">The <see cref="TimeSpan"/> interval for logging while waiting for the background queued tasks to complete. Default is 10 seconds.</param>
    /// <returns></returns>
    public static IServiceCollection AddBackgroundQueuedService(
        this IServiceCollection services,
        bool applicationOnStopWaitForTasksToComplete = false,
        TimeSpan applicationOnStopTimeoutWait = default)
    {
        applicationOnStopTimeoutWait = applicationOnStopTimeoutWait == default ? TimeSpan.FromSeconds(10) : applicationOnStopTimeoutWait;

        services.Configure<QueuedHostedServiceOptions>(opt =>
        {
            opt.EnableApplicationOnStopWait = applicationOnStopWaitForTasksToComplete;
            opt.ApplicationOnStopWaitTimeout = applicationOnStopTimeoutWait;
        });

        services.TryAddSingleton<BackgroundTaskContext>();
        services.AddHostedService<QueuedHostedService>();
        services.TryAddSingleton<IBackgroundTaskQueue, BackgroundTaskQueue>();

        return services;
    }
}
