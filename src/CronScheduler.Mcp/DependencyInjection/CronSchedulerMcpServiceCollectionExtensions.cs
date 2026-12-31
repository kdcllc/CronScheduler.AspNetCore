using System;
using System.Reflection;

using CronScheduler.Mcp;
using CronScheduler.Mcp.Internal;

using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the CronScheduler MCP server and tools.
/// </summary>
public static class CronSchedulerMcpServiceCollectionExtensions
{
    private const string Instructions =
        "These tools inspect and operate the cron jobs of this application. Call list_jobs first to learn the job names.";

    /// <summary>
    /// Adds an MCP server named <c>cronscheduler</c> with a stateless HTTP transport and the CronScheduler tools.
    /// Map it with <c>MapCronSchedulerMcp</c> and protect it with <c>RequireAuthorization</c>.
    /// </summary>
    /// <param name="services">The application services.</param>
    /// <param name="configure">Configures the tools.</param>
    /// <returns>The same <paramref name="services"/>.</returns>
    public static IServiceCollection AddCronSchedulerMcp(
        this IServiceCollection services,
        Action<CronSchedulerMcpOptions>? configure = null)
    {
        if (services == null)
        {
            throw new ArgumentNullException(nameof(services));
        }

        var version = typeof(CronSchedulerMcpOptions).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? string.Empty;

        services
            .AddMcpServer(o =>
            {
                o.ServerInfo = new Implementation { Name = "cronscheduler", Version = version };
                o.ServerInstructions = Instructions;
            })
            .WithHttpTransport(o => o.Stateless = true)
            .WithCronSchedulerTools(configure);

        return services;
    }

    /// <summary>
    /// Adds the CronScheduler tools to an MCP server of the application.
    /// </summary>
    /// <remarks>
    /// An application that maps its own MCP endpoint with <c>MapMcp</c> owns the authorization of that endpoint:
    /// the tools can run and pause jobs, so protect it, for example with <c>RequireAuthorization</c>.
    /// </remarks>
    /// <param name="builder">The MCP server builder.</param>
    /// <param name="configure">Configures the tools.</param>
    /// <returns>The same <paramref name="builder"/>.</returns>
    public static IMcpServerBuilder WithCronSchedulerTools(
        this IMcpServerBuilder builder,
        Action<CronSchedulerMcpOptions>? configure = null)
    {
        if (builder == null)
        {
            throw new ArgumentNullException(nameof(builder));
        }

        var options = builder.Services.AddOptions<CronSchedulerMcpOptions>();

        if (configure != null)
        {
            options.Configure(configure);
        }

        builder.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IConfigureOptions<McpServerOptions>, CronSchedulerToolsSetup>());
        builder.Services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<CronSchedulerMcpOptions>, CronSchedulerMcpOptionsValidator>());

        return builder;
    }
}
