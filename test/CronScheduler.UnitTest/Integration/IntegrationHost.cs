using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Internal;
using CronScheduler.Extensions.Scheduler;
using CronScheduler.UnitTest.Dashboard;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;

using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

using Xunit;

namespace CronScheduler.UnitTest.Integration;

/// <summary>A job that signals its starts, can be held open and can be made to throw.</summary>
public sealed class SignalJob : IScheduledJob
{
    private readonly SemaphoreSlim _started = new(0);
    private TaskCompletionSource? _gate;

    public SignalJob(string name)
    {
        Name = name;
    }

    public string Name { get; }

    public volatile bool Fail;

    public void Block()
    {
        _gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public void Release()
    {
        _gate?.TrySetResult();
    }

    public async Task StartedAsync()
    {
        Assert.True(
            await _started.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken),
            $"Job '{Name}' did not start.");
    }

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        var gate = _gate;
        _started.Release();

        if (gate != null)
        {
            await gate.Task.WaitAsync(cancellationToken);
        }

        if (Fail)
        {
            throw new InvalidOperationException("integration failure");
        }
    }
}

/// <summary>A job resolved from the container, registered with <c>SchedulerOptions</c> as its options type.</summary>
public sealed class TypedJob : IScheduledJob
{
    public TypedJob(SignalJob signal)
    {
        Signal = signal;
    }

    public SignalJob Signal { get; }

    public string Name => Signal.Name;

    public Task ExecuteAsync(CancellationToken cancellationToken)
    {
        return Signal.ExecuteAsync(cancellationToken);
    }
}

/// <summary>One host with the scheduler, the dashboard, the MCP endpoint and the health check.</summary>
public sealed class IntegrationHost : IAsyncDisposable
{
    public const string Failing = "flaky";
    public const string Queued = "queued";
    public const string Scheduled = "report";
    public const string DotDot = "..";
    public const string Typed = "typed";
    public const string TypedSchedule = "0 0 2 2 *";

    private readonly IHost _host;

    private IntegrationHost(IHost host, FakeTimeProvider time, SignalJob failing, SignalJob queued, SignalJob scheduled, SignalJob dotDot, SignalJob typed)
    {
        _host = host;
        Time = time;
        FailingJob = failing;
        QueuedJob = queued;
        ScheduledJob = scheduled;
        DotDotJob = dotDot;
        TypedJob = typed;
        Http = host.GetTestClient();
    }

    public FakeTimeProvider Time { get; }

    public SignalJob FailingJob { get; }

    public SignalJob QueuedJob { get; }

    public SignalJob ScheduledJob { get; }

    public SignalJob DotDotJob { get; }

    public SignalJob TypedJob { get; }

    public HttpClient Http { get; }

    public McpClient Mcp { get; private set; } = null!;

    public static async Task<IntegrationHost> StartAsync()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 30, TimeSpan.Zero));
        var failing = new SignalJob(Failing);
        var queued = new SignalJob(Queued);
        var scheduled = new SignalJob(Scheduled);
        var dotDot = new SignalJob(DotDot);
        var typed = new SignalJob(Typed);

        var host = new HostBuilder()
            .ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"SchedulerJobs:{Typed}:CronSchedule"] = TypedSchedule,
                [$"SchedulerJobs:{Typed}:CronTimeZone"] = "UTC"
            }))
            .ConfigureWebHost(web => web
                .UseTestServer()
                .ConfigureServices(services =>
                {
                    services.AddSingleton<TimeProvider>(time);
                    services.AddRouting();
                    services.AddAuthentication(HeaderAuthHandler.Scheme_)
                        .AddScheme<AuthenticationSchemeOptions, HeaderAuthHandler>(HeaderAuthHandler.Scheme_, null);
                    services.AddAuthorization(o =>
                        o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

                    // registered first, so the scheduler resolves this instance.
                    services.AddSingleton(new TypedJob(typed));
                    services.AddScheduler(b =>
                    {
                        b.AddJob(_ => failing, o => Yearly(o, OverlapPolicy.Allow), jobName: Failing);
                        b.AddJob(_ => queued, o => Yearly(o, OverlapPolicy.QueueOne), jobName: Queued);
                        b.AddJob(_ => scheduled, o => Yearly(o, OverlapPolicy.Skip), jobName: Scheduled);
                        b.AddJob(_ => dotDot, o => Yearly(o, OverlapPolicy.Skip), jobName: DotDot);
                        b.AddJob<TypedJob, SchedulerOptions>(jobName: Typed);
                    });
                    services.AddCronSchedulerDashboard();
                    services.AddCronSchedulerMcp();

                    // the MCP server of the application, with the tools' authorization left at its default.
                    services.AddMcpServer().WithCronSchedulerTools();
                    services.AddHealthChecks().AddCronScheduler();
                })
                .Configure(app =>
                {
                    app.UseRouting();
                    app.UseAuthentication();

                    // without the middleware an anonymous call reaches /agent, where only the tools refuse it.
                    app.UseWhen(
                        context => !context.Request.Path.StartsWithSegments("/agent"),
                        branch => branch.UseAuthorization());
                    app.UseEndpoints(endpoints =>
                    {
                        endpoints.MapCronSchedulerDashboard("/cron").RequireAuthorization();
                        endpoints.MapCronSchedulerMcp("/mcp").RequireAuthorization();
                        endpoints.MapMcp("/agent");
                    });
                }))
            .Build();

        await host.StartAsync(TestContext.Current.CancellationToken);

        var result = new IntegrationHost(host, time, failing, queued, scheduled, dotDot, typed);
        result.Mcp = await result.ConnectMcpAsync("/mcp");

        return result;
    }

    /// <summary>
    /// Moves the clock and wakes the scheduler loop, so that it reads the jobs at the new time
    /// however long it meant to sleep.
    /// </summary>
    public void Advance(TimeSpan by)
    {
        Time.Advance(by);
        ((SchedulerRegistration)_host.Services.GetRequiredService<ISchedulerRegistration>()).Wake();
    }

    /// <summary>Completes when no run of any job is tracked, so its history is recorded.</summary>
    public async Task RunsCompletedAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await _host.Services.GetRequiredService<JobRunner>().WaitForRunsAsync(timeout.Token);
        Assert.False(timeout.IsCancellationRequested, "Timed out waiting for the runs to complete.");
    }

    public Task<HealthReport> HealthAsync()
    {
        return _host.Services.GetRequiredService<HealthCheckService>().CheckHealthAsync(TestContext.Current.CancellationToken);
    }

    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? body = null, bool authenticated = true)
    {
        using var request = new HttpRequestMessage(method, url);

        if (authenticated)
        {
            request.Headers.Add("X-Test-User", "1");
        }

        if (method != HttpMethod.Get)
        {
            request.Headers.Add("X-CronScheduler-Dashboard", "1");
        }

        if (body != null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        return await Http.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public async Task<JsonElement> DashboardAsync(HttpMethod method, string url, string? body = null)
    {
        using var response = await SendAsync(method, url, body);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, $"{method} {url}: {(int)response.StatusCode} {text}");

        return text.Length == 0 ? default : Parse(text);
    }

    public Task<JsonElement> ToolAsync(string tool, params (string Name, object? Value)[] arguments)
    {
        return ToolAsync(Mcp, tool, arguments);
    }

    public async Task<JsonElement> ToolAsync(McpClient client, string tool, params (string Name, object? Value)[] arguments)
    {
        var result = await CallAsync(client, tool, arguments);
        var text = Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
        Assert.True(result.IsError != true, text);

        return Parse(text);
    }

    public async Task<CallToolResult> CallAsync(McpClient client, string tool, params (string Name, object? Value)[] arguments)
    {
        return await client.CallToolAsync(
            tool,
            arguments.ToDictionary(a => a.Name, a => a.Value),
            cancellationToken: TestContext.Current.CancellationToken);
    }

    public Task<McpClient> ConnectMcpAsync(string path, bool authenticated = true)
    {
        var options = new HttpClientTransportOptions
        {
            Endpoint = new Uri(Http.BaseAddress!, path),
            TransportMode = HttpTransportMode.StreamableHttp
        };

        if (authenticated)
        {
            options.AdditionalHeaders = new Dictionary<string, string> { ["X-Test-User"] = "1" };
        }

        var transport = new HttpClientTransport(options, Http, loggerFactory: null, ownsHttpClient: false);

        return McpClient.CreateAsync(transport, cancellationToken: TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        FailingJob.Release();
        QueuedJob.Release();
        ScheduledJob.Release();
        DotDotJob.Release();
        TypedJob.Release();
        await Mcp.DisposeAsync();
        Http.Dispose();
        await _host.StopAsync();
        _host.Dispose();
    }

    private static void Yearly(SchedulerOptions options, OverlapPolicy overlap)
    {
        // far enough ahead that only a trigger or a new schedule runs it.
        options.CronSchedule = "0 0 1 1 *";
        options.CronTimeZone = "UTC";
        options.OverlapPolicy = overlap;
    }

    private static JsonElement Parse(string text)
    {
        using var document = JsonDocument.Parse(text);

        return document.RootElement.Clone();
    }
}
