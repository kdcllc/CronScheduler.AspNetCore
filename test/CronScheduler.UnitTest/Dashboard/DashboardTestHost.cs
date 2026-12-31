using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Dashboard;
using CronScheduler.Extensions.Monitoring;
using CronScheduler.Extensions.Scheduler;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Xunit;

namespace CronScheduler.UnitTest.Dashboard;

/// <summary>Authenticates a request that carries the <c>X-Test-User</c> header.</summary>
public sealed class HeaderAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string Scheme_ = "Header";

    public HeaderAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.ContainsKey("X-Test-User"))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.Name, "tester") }, Scheme.Name);

        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
    }
}

/// <summary>A job that runs until it is released.</summary>
public sealed class GateJob : IScheduledJob
{
    private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public GateJob(string name)
    {
        Name = name;
    }

    public string Name { get; }

    public void Release()
    {
        _release.TrySetResult();
    }

    public Task ExecuteAsync(CancellationToken cancellationToken)
    {
        return _release.Task.WaitAsync(cancellationToken);
    }
}

public sealed record PipelineSettings
{
    /// <summary>Gets a value indicating whether the policy is chained on the dashboard group.</summary>
    public bool RequireAuthorization { get; init; } = true;

    public bool UseAuthentication { get; init; } = true;

    public bool UseAuthorization { get; init; } = true;

    public bool FallbackPolicy { get; init; }

    public Action<IEndpointConventionBuilder>? Conventions { get; init; }

    public Action<CronSchedulerDashboardOptions>? Options { get; init; }

    public string PathBase { get; init; } = string.Empty;

    public string Pattern { get; init; } = "/cron";

    /// <summary>Gets the names of jobs registered next to <see cref="DashboardTestHost.JobName"/>.</summary>
    public string[] ExtraJobs { get; init; } = [];

    /// <summary>Gets further registrations; startup jobs run before the server starts.</summary>
    public Action<IServiceCollection>? Services { get; init; }
}

public sealed class DashboardTestHost : IAsyncDisposable
{
    public const string JobName = "report job";

    private readonly IHost _host;

    private DashboardTestHost(IHost host, GateJob job)
    {
        _host = host;
        Job = job;
        Client = host.GetTestClient();
    }

    public HttpClient Client { get; }

    public GateJob Job { get; }

    public IServiceProvider Services => _host.Services;

    public ISchedulerMonitor Monitor => Services.GetRequiredService<ISchedulerMonitor>();

    public static async Task<DashboardTestHost> StartAsync(PipelineSettings? settings = null)
    {
        settings ??= new PipelineSettings();
        var job = new GateJob(JobName);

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
                    services.AddScheduler(b =>
                    {
                        AddGateJob(b, job);

                        foreach (var name in settings.ExtraJobs)
                        {
                            AddGateJob(b, new GateJob(name));
                        }
                    });
                    services.AddCronSchedulerDashboard(settings.Options);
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
                    app.Use((context, next) =>
                    {
                        if (settings.PathBase.Length > 0)
                        {
                            context.Request.PathBase = new PathString(settings.PathBase);
                        }

                        return next(context);
                    });
                    app.UseRouting();

                    if (settings.UseAuthentication)
                    {
                        app.UseAuthentication();
                    }

                    if (settings.UseAuthorization)
                    {
                        app.UseAuthorization();
                    }

                    app.UseEndpoints(endpoints =>
                    {
                        var group = endpoints.MapCronSchedulerDashboard(settings.Pattern);

                        if (settings.RequireAuthorization)
                        {
                            group.RequireAuthorization();
                        }

                        settings.Conventions?.Invoke(group);
                    });
                }))
            .Build();

        if (host.Services.GetService<CronScheduler.Extensions.StartupInitializer.StartupJobInitializer>() != null)
        {
            await host.RunStartupJobsAsync(TestContext.Current.CancellationToken);
        }

        await host.StartAsync(TestContext.Current.CancellationToken);

        return new DashboardTestHost(host, job);
    }

    private static void AddGateJob(SchedulerBuilder builder, GateJob job)
    {
        builder.AddJob(
            _ => job,
            o =>
            {
                // far enough ahead that only a manual trigger runs it.
                o.CronSchedule = "0 0 1 1 *";
                o.CronTimeZone = "UTC";
            },
            jobName: job.Name);
    }

    public async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string url,
        string? body = null,
        bool authenticated = true,
        bool csrfHeader = true,
        string contentType = "application/json")
    {
        using var request = new HttpRequestMessage(method, url);

        if (authenticated)
        {
            request.Headers.Add("X-Test-User", "1");
        }

        if (csrfHeader && method != HttpMethod.Get)
        {
            request.Headers.Add("X-CronScheduler-Dashboard", "1");
        }

        if (body != null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, contentType);
        }

        return await Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public Task<HttpResponseMessage> GetAsync(string url, bool authenticated = true)
    {
        return SendAsync(HttpMethod.Get, url, authenticated: authenticated);
    }

    public async Task<JsonElement> GetJsonAsync(string url)
    {
        using var response = await GetAsync(url);
        response.EnsureSuccessStatusCode();

        return await ReadJsonAsync(response);
    }

    public static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        return document.RootElement.Clone();
    }

    public async ValueTask DisposeAsync()
    {
        Job.Release();
        Client.Dispose();
        await _host.StopAsync();
        _host.Dispose();
    }
}
