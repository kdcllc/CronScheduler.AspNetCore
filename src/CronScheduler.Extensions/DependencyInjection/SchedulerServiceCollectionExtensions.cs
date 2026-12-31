using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;

using CronScheduler.Extensions.Internal;
using CronScheduler.Extensions.Monitoring;
using CronScheduler.Extensions.Scheduler;
using CronScheduler.Extensions.Storage;

using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// An Extension method to register <see cref="SchedulerHostedService"/>.
/// https://github.com/aspnet/Hosting/blob/a3dd609ae667adcb6eb062125d76f9a76a82f7b4/src/Microsoft.Extensions.Hosting.Abstractions/ServiceCollectionHostedServiceExtensions.cs#L17.
/// </summary>
public static class SchedulerServiceCollectionExtensions
{
    /// <summary>
    /// Adds <see cref="SchedulerHostedService"/> service without global error handler <see cref="UnobservedTaskExceptionEventArgs"/>.
    /// Manually register jobs.
    /// </summary>
    /// <param name="services"></param>
    /// <returns></returns>
    public static IServiceCollection AddScheduler(this IServiceCollection services)
    {
        CreateInstance(services);
        return services;
    }

    /// <summary>
    /// Adds <see cref="SchedulerHostedService"/> service with global error handler <see cref="UnobservedTaskExceptionEventArgs"/>.
    /// Manually register jobs.
    /// </summary>
    /// <param name="services"></param>
    /// <param name="unobservedTaskExceptionHandler"></param>
    /// <returns></returns>
    public static IServiceCollection AddScheduler(
        this IServiceCollection services,
        EventHandler<UnobservedTaskExceptionEventArgs> unobservedTaskExceptionHandler)
    {
        CreateInstance(services, unobservedTaskExceptionHandler);
        return services;
    }

    /// <summary>
    /// Adds <see cref="SchedulerHostedService"/> service with ability to register all of the cron job inside the context with
    /// global error handler <see cref="UnobservedTaskExceptionEventArgs"/>.
    /// </summary>
    /// <param name="services">The available registered application services.</param>
    /// <param name="createUnobservedTaskExceptionHandler">The function to create an event handler that handles unobserved exceptions during the lifetime of the cron job.</param>
    public static IServiceCollection AddScheduler(
        this IServiceCollection services,
        Func<IServiceProvider, EventHandler<UnobservedTaskExceptionEventArgs>> createUnobservedTaskExceptionHandler)
    {
        CreateInstance(services, createUnobservedTaskExceptionHandler);
        return services;
    }

    /// <summary>
    /// Adds <see cref="SchedulerHostedService"/> service with ability to register all of the cron job inside the context with
    /// global error handler <see cref="UnobservedTaskExceptionEventArgs"/>.
    /// </summary>
    /// <param name="services">The available registered application services.</param>
    /// <param name="config">The function to configure this scheduler job.</param>
    public static IServiceCollection AddScheduler(this IServiceCollection services, Action<SchedulerBuilder> config)
    {
        var builder = new SchedulerBuilder(services);
        config(builder);

        CreateInstance(builder.Services, sp => builder.CreateUnobservedTaskExceptionHandler?.Invoke(sp));

        return builder.Services;
    }

    /// <summary>
    /// Adds <see cref="IScheduledJob"/> job to DI without support for <see cref="UnobservedTaskExceptionEventArgs"/> delegate.
    /// </summary>
    /// <typeparam name="TJob">The type of the schedule job.</typeparam>
    /// <typeparam name="TJobOptions">The options to be using for the job.</typeparam>
    /// <param name="services">The DI services.</param>
    /// <param name="configure"></param>
    /// <param name="sectionName">The section name of the configuration for the job.</param>
    /// <param name="jobName">The name for the schedule job.</param>
    /// <returns></returns>
#if NET
    [RequiresUnreferencedCode(SchedulerBuilder.ReflectionBindingMessage)]
    [RequiresDynamicCode(SchedulerBuilder.ReflectionBindingMessage)]
#endif
    public static IServiceCollection AddSchedulerJob<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TJob, TJobOptions>(
        this IServiceCollection services,
        Action<TJobOptions>? configure = default,
        string sectionName = "SchedulerJobs",
        string? jobName = default)
        where TJob : class, IScheduledJob
        where TJobOptions : SchedulerOptions, new()
    {
        var builder = new SchedulerBuilder(services);

        // add job with configuration settings
        builder.AddJob<TJob, TJobOptions>(configure, sectionName, jobName);

        CreateInstance(builder.Services);

        return builder.Services;
    }

    private static void CreateInstance(
        IServiceCollection services,
        EventHandler<UnobservedTaskExceptionEventArgs>? unobservedTaskExceptionHandler = default)
    {
        CreateInstance(services, _ => unobservedTaskExceptionHandler);
    }

    private static void CreateInstance(
        IServiceCollection services,
        Func<IServiceProvider, EventHandler<UnobservedTaskExceptionEventArgs>?> createUnobservedTaskExceptionHandler)
    {
        services.TryAddSingleton(TimeProvider.System);

        services.TryAddSingleton<ISchedulerRegistration, SchedulerRegistration>();

        services.TryAddSingleton<JobRunner>();

        // a UseOptionsStore call made before this one wins over the default.
        services.TryAddSingleton<ISchedulerOptionsStore, ConfigurationSchedulerOptionsStore>();
        services.TryAddSingleton<SchedulerOptionsStoreState>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IPostConfigureOptions<SchedulerOptions>, SchedulerOptionsStoreBinding>());

        services.TryAddSingleton<SchedulerControl>();
        services.TryAddSingleton<ISchedulerControl>(sp => sp.GetRequiredService<SchedulerControl>());

        // monitoring and live schedule edits; SchedulerMonitorOptions is set with services.Configure.
        services.AddOptions();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SchedulerMonitorOptions>, SchedulerMonitorOptionsValidator>());
        services.TryAddSingleton<RunHistoryStore>();
        services.TryAddSingleton<StartupJobHistory>();
        services.TryAddSingleton<SchedulerMonitor>();
        services.TryAddSingleton<ISchedulerMonitor>(sp => sp.GetRequiredService<SchedulerMonitor>());
        services.TryAddSingleton<ScheduleEditor>();
        services.TryAddSingleton<IScheduleEditor>(sp => sp.GetRequiredService<ScheduleEditor>());

        // an explicit SchedulerBuilder.ValidateOnStart call wins over this default.
        services.TryAddSingleton(new SchedulerValidationSettings(true));

        // must be registered before the scheduler, so it starts first.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, SchedulerValidator>());

        // should prevent from double registrations.
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, SchedulerHostedService>(sp =>
        {
            var registry = sp.GetRequiredService<ISchedulerRegistration>();

            var instance = new SchedulerHostedService(
                registry,
                sp.GetRequiredService<JobRunner>(),
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<SchedulerControl>());

            var unobservedTaskExceptionHandler = createUnobservedTaskExceptionHandler(sp);
            if (unobservedTaskExceptionHandler != null)
            {
                instance.UnobservedTaskException += unobservedTaskExceptionHandler;
            }

            return instance;
        }));
    }
}
