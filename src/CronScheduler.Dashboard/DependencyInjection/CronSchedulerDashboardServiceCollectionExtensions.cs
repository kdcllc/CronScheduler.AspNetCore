using System;

using CronScheduler.Dashboard;
using CronScheduler.Dashboard.Internal;

using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the CronScheduler dashboard.
/// </summary>
public static class CronSchedulerDashboardServiceCollectionExtensions
{
    /// <summary>
    /// Adds the services of the CronScheduler dashboard. Map it with <c>MapCronSchedulerDashboard</c>
    /// and protect it with <c>RequireAuthorization</c>.
    /// </summary>
    /// <param name="services">The application services.</param>
    /// <param name="configure">Configures the dashboard.</param>
    /// <returns>The same <paramref name="services"/>.</returns>
    public static IServiceCollection AddCronSchedulerDashboard(
        this IServiceCollection services,
        Action<CronSchedulerDashboardOptions>? configure = null)
    {
        if (services == null)
        {
            throw new ArgumentNullException(nameof(services));
        }

        var options = services.AddOptions<CronSchedulerDashboardOptions>();

        if (configure != null)
        {
            options.Configure(configure);
        }

        if (services.TryGetMarker())
        {
            return services;
        }

        options.Validate(
            o => o.RefreshIntervalSeconds >= 1 && o.RefreshIntervalSeconds <= 300,
            "CronSchedulerDashboardOptions.RefreshIntervalSeconds must be from 1 to 300.");
        services.TryAddSingleton<DashboardMarker>();

        return services;
    }

    private static bool TryGetMarker(this IServiceCollection services)
    {
        foreach (var descriptor in services)
        {
            if (descriptor.ServiceType == typeof(DashboardMarker))
            {
                return true;
            }
        }

        return false;
    }
}
