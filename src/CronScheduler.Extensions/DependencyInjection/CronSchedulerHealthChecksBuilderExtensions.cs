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
    /// <param name="name">
    /// The name of the check. A check named with the empty default name (<see cref="Options.Options.DefaultName"/>)
    /// shares the unnamed options, so its <paramref name="configure"/> changes the options of every check that reads them.
    /// </param>
    /// <param name="tags">The tags of the check.</param>
    /// <param name="configure">
    /// Configures the thresholds of this check only. The options are named after the check: they start from the unnamed
    /// <see cref="CronSchedulerHealthCheckOptions"/> configuration, then <paramref name="configure"/> is applied.
    /// For a check named with the empty default name (<see cref="Options.Options.DefaultName"/>) they are the unnamed
    /// options, so it changes the options of every check that reads them.
    /// </param>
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

        var options = builder.Services.AddOptions<CronSchedulerHealthCheckOptions>(name);

        // a check with the default name shares the unnamed options; copying them would recurse.
        if (name != Options.Options.DefaultName)
        {
            options.Configure<IServiceProvider>((o, sp) =>
            {
                var unnamed = sp.GetRequiredService<IOptionsFactory<CronSchedulerHealthCheckOptions>>()
                    .Create(Options.Options.DefaultName);

                unnamed.CopyTo(o);
            });
        }

        if (configure != null)
        {
            options.Configure(configure);
        }

        return builder.Add(new HealthCheckRegistration(
            name,
            sp => new CronSchedulerHealthCheck(
                sp.GetRequiredService<ISchedulerMonitor>(),
                Options.Options.Create(sp.GetRequiredService<IOptionsMonitor<CronSchedulerHealthCheckOptions>>().Get(name))),
            failureStatus: null,
            tags));
    }
}
