using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Scheduler;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

// Published with Native AOT in CI: exits 0 only when the dashboard serves and protects its endpoints.
const string scheme = "Header";
const string jobName = "CanaryJob";

var builder = WebApplication.CreateSlimBuilder(args);
builder.WebHost.UseUrls("http://127.0.0.1:0");

builder.Services.AddAuthentication(scheme)
    .AddScheme<AuthenticationSchemeOptions, HeaderAuthHandler>(scheme, null);
builder.Services.AddAuthorization();
builder.Services.AddScheduler(scheduler => scheduler.AddJob(
    _ => new CanaryJob(),
    options =>
    {
        options.CronSchedule = "0 0 1 1 *";
        options.CronTimeZone = "UTC";
    },
    jobName: jobName));
builder.Services.AddCronSchedulerDashboard();

await using var app = builder.Build();
app.MapCronSchedulerDashboard().RequireAuthorization();

await app.StartAsync();

using var client = new HttpClient { BaseAddress = new Uri(app.Urls.First()), Timeout = TimeSpan.FromSeconds(10) };

// every check runs and prints before the result is decided.
var results = new List<bool>
{
    await CheckAsync("/cron/", authenticated: true, HttpStatusCode.OK, "<base href=\"/cron/\">"),
    await CheckAsync("/cron/assets/app.js", authenticated: true, HttpStatusCode.OK, "X-CronScheduler-Dashboard"),
    await CheckAsync("/cron/api/jobs", authenticated: true, HttpStatusCode.OK, $"\"name\":\"{jobName}\""),
    await CheckAsync("/cron/api/jobs", authenticated: false, HttpStatusCode.Unauthorized, string.Empty)
};

await app.StopAsync();

return results.All(ok => ok) ? 0 : 1;

async Task<bool> CheckAsync(string path, bool authenticated, HttpStatusCode expected, string content)
{
    using var request = new HttpRequestMessage(HttpMethod.Get, path);

    if (authenticated)
    {
        request.Headers.Add("X-Canary-User", "1");
    }

    using var response = await client.SendAsync(request);
    var body = await response.Content.ReadAsStringAsync();
    var ok = response.StatusCode == expected && body.Contains(content, StringComparison.Ordinal);

    Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {path} authenticated={authenticated} status={(int)response.StatusCode}");

    return ok;
}

internal sealed class CanaryJob : IScheduledJob
{
    public string Name => nameof(CanaryJob);

    public Task ExecuteAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}

internal sealed class HeaderAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.ContainsKey("X-Canary-User"))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "canary")], Scheme.Name));

        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
    }
}
