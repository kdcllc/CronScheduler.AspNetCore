using System;

using CronScheduler.Extensions.Scheduler;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CronScheduler.Extensions.Internal;

/// <summary>
/// Registration of named options that are reloaded when their configuration section changes.
/// </summary>
internal static class ConfigurationChangeTokenSourceExtensions
{
    /// <summary>
    /// Makes <see cref="IOptionsMonitor{TOptions}"/> raise OnChange for <paramref name="name"/>
    /// when the configuration section reloads.
    /// </summary>
    public static IServiceCollection AddConfigurationChangeTokenSource<TOptions>(
        this IServiceCollection services,
        string sectionName,
        string name)
    {
        return services.AddSingleton<IOptionsChangeTokenSource<TOptions>>(
            sp => new ConfigurationChangeTokenSource<TOptions>(name, sp.GetRequiredService<IConfiguration>().GetSection(sectionName)));
    }

    /// <summary>
    /// Binds the named <see cref="SchedulerOptions"/> to the section, then applies <paramref name="configure"/>.
    /// Not generic, so the configuration binding generator sees the concrete type.
    /// </summary>
    public static IServiceCollection AddSchedulerOptionsBinding(
        this IServiceCollection services,
        string sectionName,
        string name,
        Action<SchedulerOptions> configure)
    {
        services.AddOptions<SchedulerOptions>(name)
            .Configure<IConfiguration>((options, configuration) =>
            {
                configuration.Bind(sectionName, options);
                configure(options);
            });

        return services.AddConfigurationChangeTokenSource<SchedulerOptions>(sectionName, name);
    }
}
