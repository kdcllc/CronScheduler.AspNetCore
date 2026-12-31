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
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;

using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

using Xunit;

namespace CronScheduler.UnitTest.Integration;

/// <summary>A fake clock that signals every timer the scheduler loop creates.</summary>
public sealed class SignalingTime : FakeTimeProvider
{
    private readonly object _gate = new();
    private readonly List<(TimeSpan DueTime, TaskCompletionSource Source)> _waiters = new();

    public SignalingTime()
        : base(new DateTimeOffset(2026, 1, 1, 0, 0, 30, TimeSpan.Zero))
    {
    }

    /// <summary>Completes when a timer with exactly this due time is created after this call.</summary>
    public Task NextTimerAsync(TimeSpan dueTime)
    {
        var source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        lock (_gate)
        {
            _waiters.Add((dueTime, source));
        }

        return source.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, dueTime, period);

        lock (_gate)
        {
            foreach (var (_, source) in _waiters.Where(w => w.DueTime == dueTime))
            {
                source.TrySetResult();
            }
        }

        return timer;
    }
}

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

/// <summary>One host with the scheduler, the dashboard, the MCP endpoint and the health check.</summary>
public sealed class IntegrationHost : IAsyncDisposable
{
    public const string Failing = "flaky";
    public const string Queued = "queued";
    public const string Scheduled = "report";

    private readonly IHost _host;

    private IntegrationHost(IHost host, SignalingTime time, SignalJob failing, SignalJob queued, SignalJob scheduled)
    {
        _host = host;
        Time = time;
        FailingJob = failing;
        QueuedJob = queued;
        ScheduledJob = scheduled;
        Http = host.GetTestClient();
    }

    public SignalingTime Time { get; }

    public SignalJob FailingJob { get; }

    public SignalJob QueuedJob { get; }

    public SignalJob ScheduledJob { get; }

    public HttpClient Http { get; }

    public McpClient Mcp { get; private set; } = null!;

    public static async Task<IntegrationHost> StartAsync()
    {
        var time = new SignalingTime();
        var failing = new SignalJob(Failing);
        var queued = new SignalJob(Queued);
        var scheduled = new SignalJob(Scheduled);

        var host = new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .ConfigureServices(services =>
                {
                    services.AddSingleton<TimeProvider>(time);
                    services.AddRouting();
                    services.AddAuthentication(HeaderAuthHandler.Scheme_)
                        .AddScheme<AuthenticationSchemeOptions, HeaderAuthHandler>(HeaderAuthHandler.Scheme_, null);
                    services.AddAuthorization();
                    services.AddScheduler(b =>
                    {
                        b.AddJob(_ => failing, o => Yearly(o, OverlapPolicy.Allow), jobName: Failing);
                        b.AddJob(_ => queued, o => Yearly(o, OverlapPolicy.QueueOne), jobName: Queued);
                        b.AddJob(_ => scheduled, o => Yearly(o, OverlapPolicy.Skip), jobName: Scheduled);
                    });
                    services.AddCronSchedulerDashboard();
                    services.AddCronSchedulerMcp();
                    services.AddHealthChecks().AddCronScheduler();
                })
                .Configure(app =>
                {
                    app.UseRouting();
                    app.UseAuthentication();
                    app.UseAuthorization();
                    app.UseEndpoints(endpoints =>
                    {
                        endpoints.MapCronSchedulerDashboard("/cron").RequireAuthorization();
                        endpoints.MapCronSchedulerMcp("/mcp").RequireAuthorization();
                    });
                }))
            .Build();

        // the loop is asleep once it created its first timer.
        var asleep = time.NextTimerAsync(TimeSpan.FromSeconds(30));
        await host.StartAsync(TestContext.Current.CancellationToken);
        await asleep;

        var result = new IntegrationHost(host, time, failing, queued, scheduled);
        result.Mcp = await result.ConnectMcpAsync();

        return result;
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

    public async Task<JsonElement> ToolAsync(string tool, params (string Name, object? Value)[] arguments)
    {
        var result = await Mcp.CallToolAsync(
            tool,
            arguments.ToDictionary(a => a.Name, a => a.Value),
            cancellationToken: TestContext.Current.CancellationToken);
        var text = Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
        Assert.True(result.IsError != true, text);

        return Parse(text);
    }

    public async ValueTask DisposeAsync()
    {
        FailingJob.Release();
        QueuedJob.Release();
        ScheduledJob.Release();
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

    private Task<McpClient> ConnectMcpAsync()
    {
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri(Http.BaseAddress!, "/mcp"),
                TransportMode = HttpTransportMode.StreamableHttp,
                AdditionalHeaders = new Dictionary<string, string> { ["X-Test-User"] = "1" }
            },
            Http,
            loggerFactory: null,
            ownsHttpClient: false);

        return McpClient.CreateAsync(transport, cancellationToken: TestContext.Current.CancellationToken);
    }
}
