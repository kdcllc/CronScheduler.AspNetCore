using System;

using CronScheduler.Dashboard.Internal;
using CronScheduler.Extensions.Monitoring;

using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Microsoft.AspNetCore.Builder;

/// <summary>
/// Maps the CronScheduler dashboard.
/// </summary>
public static class CronSchedulerDashboardEndpointRouteBuilderExtensions
{
    /// <summary>
    /// Maps the dashboard UI and its JSON API. Every request is refused unless an authorization policy applies:
    /// chain <c>RequireAuthorization</c> on the returned group, or configure a fallback policy.
    /// </summary>
    /// <param name="endpoints">The route builder.</param>
    /// <param name="pattern">The path of the dashboard.</param>
    /// <returns>The group that holds every dashboard endpoint.</returns>
    /// <exception cref="InvalidOperationException">The dashboard or the scheduler is not registered.</exception>
    public static RouteGroupBuilder MapCronSchedulerDashboard(this IEndpointRouteBuilder endpoints, string pattern = "/cron")
    {
        if (endpoints == null)
        {
            throw new ArgumentNullException(nameof(endpoints));
        }

        if (pattern == null)
        {
            throw new ArgumentNullException(nameof(pattern));
        }

        var isService = endpoints.ServiceProvider.GetRequiredService<IServiceProviderIsService>();

        if (!isService.IsService(typeof(DashboardMarker)))
        {
            throw new InvalidOperationException("Call services.AddCronSchedulerDashboard() before MapCronSchedulerDashboard().");
        }

        if (!isService.IsService(typeof(ISchedulerMonitor)))
        {
            throw new InvalidOperationException("Call services.AddScheduler() before MapCronSchedulerDashboard().");
        }

        var group = endpoints.MapGroup(pattern);
        DashboardEndpoints.Map(group);

        return group;
    }
}
