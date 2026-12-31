using System;
using System.Collections.Generic;

using CronScheduler.Extensions.Diagnostics;
using CronScheduler.Extensions.Monitoring;

using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Extension methods to register the <see cref="CronSchedulerHealthCheck"/>.
/// </summary>
public static class CronSchedulerHealthChecksBuilderExtensions
{
    /// <summary>
    /// Adds the health check of the scheduler. It requires <c>AddScheduler</c>.
    /// </summary>
    /// <param name="builder">The health checks builder.</param>
    /// <param name="name">The name of the check.</param>
    /// <param name="tags">The tags of the check.</param>
    /// <param name="configure">Configures the thresholds.</param>
    /// <returns>The health checks builder.</returns>
    public static IHealthChecksBuilder AddCronScheduler(
        this IHealthChecksBuilder builder,
        string name = "cronscheduler",
        IEnumerable<string>? tags = null,
        Action<CronSchedulerHealthCheckOptions>? configure = null)
    {
        if (builder == null)
        {
            throw new ArgumentNullException(nameof(builder));
        }

        builder.Services.AddOptions();

        if (configure != null)
        {
            builder.Services.Configure(configure);
        }

        return builder.Add(new HealthCheckRegistration(
            name,
            sp => new CronSchedulerHealthCheck(
                sp.GetRequiredService<ISchedulerMonitor>(),
                sp.GetRequiredService<IOptions<CronSchedulerHealthCheckOptions>>()),
            failureStatus: null,
            tags));
    }
}
