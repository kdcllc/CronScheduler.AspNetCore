using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Internal;
using CronScheduler.Extensions.Monitoring;
using CronScheduler.Mcp;
using CronScheduler.UnitTest.Dashboard;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

using Xunit;

namespace CronScheduler.UnitTest.Mcp;

public sealed record McpSettings
{
    public bool RequireAuthorization { get; init; } = true;

    public bool UseAuthorization { get; init; } = true;

    public bool FallbackPolicy { get; init; }

    /// <summary>Gets a value indicating whether the tools are added to an MCP server of the application.</summary>
    public bool CustomServer { get; init; }

    public Action<IEndpointConventionBuilder>? Conventions { get; init; }

    public Action<CronSchedulerMcpOptions>? Options { get; init; }

    /// <summary>Gets the registrations that replace services of the scheduler.</summary>
    public Action<IServiceCollection>? Services { get; init; }
}

public sealed class McpTestHost : IAsyncDisposable
{
    public const string JobName = "report job";

    private readonly IHost _host;
    private readonly string _path;

    private McpTestHost(IHost host, GateJob job, string path)
    {
        _host = host;
        _path = path;
        Job = job;
        Http = host.GetTestClient();
    }

    public HttpClient Http { get; }

    public GateJob Job { get; }

    public IServiceProvider Services => _host.Services;

    public ISchedulerMonitor Monitor => Services.GetRequiredService<ISchedulerMonitor>();

    public static async Task<McpTestHost> StartAsync(McpSettings? settings = null)
    {
        settings ??= new McpSettings();
        var job = new GateJob(JobName);
        var path = settings.CustomServer ? "/custom" : "/mcp/cronscheduler";

        var host = new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .ConfigureServices(services =>
                {
                    services.AddRouting();
                    services.AddAuthentication(HeaderAuthHandler.Scheme_)
                        .AddScheme<AuthenticationSchemeOptions, HeaderAuthHandler>(HeaderAuthHandler.Scheme_, null);
                    services.AddAuthorization(o =>
                    {
                        if (settings.FallbackPolicy)
                        {
                            o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
                        }
                    });
                    services.AddScheduler(b => b.AddJob(
                        _ => job,
                        o =>
                        {
                            // far enough ahead that only a manual trigger runs it.
                            o.CronSchedule = "0 0 1 1 *";
                            o.CronTimeZone = "UTC";
                        },
                        jobName: JobName));

                    if (settings.CustomServer)
                    {
                        services.AddMcpServer()
                            .WithHttpTransport(o => o.Stateless = true)
                            .WithCronSchedulerTools(settings.Options);
                    }
                    else
                    {
                        services.AddCronSchedulerMcp(settings.Options);
                    }

                    settings.Services?.Invoke(services);
                })
                .Configure(app =>
                {
                    // the endpoint middleware throws on unhandled authorization metadata; a real server answers 500.
                    app.Use(async (context, next) =>
                    {
                        try
                        {
                            await next(context);
                        }
                        catch (InvalidOperationException)
                        {
                            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
                        }
                    });
                    app.UseRouting();
                    app.UseAuthentication();

                    if (settings.UseAuthorization)
                    {
                        app.UseAuthorization();
                    }

                    app.UseEndpoints(endpoints =>
                    {
                        var builder = settings.CustomServer
                            ? endpoints.MapMcp("/custom")
                            : endpoints.MapCronSchedulerMcp();

                        if (settings.RequireAuthorization)
                        {
                            builder.RequireAuthorization();
                        }

                        settings.Conventions?.Invoke(builder);
                    });
                }))
            .Build();

        await host.StartAsync(TestContext.Current.CancellationToken);

        return new McpTestHost(host, job, path);
    }

    /// <summary>
    /// Lets the job finish, waits for every tracked run and returns the history. A run is tracked before the
    /// trigger answers, but recorded later, so only the drained history proves that nothing ran.
    /// </summary>
    public async Task<IReadOnlyList<JobRunRecord>> DrainRunsAsync()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        Job.Release();

        await Services.GetRequiredService<JobRunner>().WaitForRunsAsync(timeout.Token);

        return Monitor.GetRuns(JobName);
    }

    public Task<McpClient> ConnectAsync(bool authenticated = true)
    {
        var options = new HttpClientTransportOptions
        {
            Endpoint = new Uri(Http.BaseAddress!, _path),
            TransportMode = HttpTransportMode.StreamableHttp
        };

        if (authenticated)
        {
            options.AdditionalHeaders = new Dictionary<string, string> { ["X-Test-User"] = "1" };
        }

        var transport = new HttpClientTransport(options, Http, loggerFactory: null, ownsHttpClient: false);

        return McpClient.CreateAsync(transport, cancellationToken: TestContext.Current.CancellationToken);
    }

    public static async Task<CallToolResult> CallAsync(McpClient client, string tool, params (string Name, object? Value)[] arguments)
    {
        return await client.CallToolAsync(
            tool,
            arguments.ToDictionary(a => a.Name, a => a.Value),
            cancellationToken: TestContext.Current.CancellationToken);
    }

    public static string Text(CallToolResult result)
    {
        return Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
    }

    public static async Task<JsonElement> CallJsonAsync(McpClient client, string tool, params (string Name, object? Value)[] arguments)
    {
        var result = await CallAsync(client, tool, arguments);
        var text = Text(result);
        Assert.True(result.IsError != true, text);

        using var document = JsonDocument.Parse(text);

        return document.RootElement.Clone();
    }

    public async ValueTask DisposeAsync()
    {
        Job.Release();
        Http.Dispose();
        await _host.StopAsync();
        _host.Dispose();
    }
}
