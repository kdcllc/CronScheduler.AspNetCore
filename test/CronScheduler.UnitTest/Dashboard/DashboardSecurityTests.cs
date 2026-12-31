using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

using Xunit;

namespace CronScheduler.UnitTest.Dashboard;

public class DashboardSecurityTests
{
    private const string Job = "/cron/api/jobs/report%20job";
    private const string Schedule = "{\"cronSchedule\":\"*/5 * * * *\",\"cronTimeZone\":\"UTC\"}";

    public static TheoryData<string, string, string?> Mutations => new()
    {
        { "POST", Job + "/trigger", null },
        { "POST", Job + "/pause", null },
        { "POST", Job + "/resume", null },
        { "PUT", Job + "/schedule", Schedule }
    };

    [Theory]
    [MemberData(nameof(Mutations))]
    [InlineData("POST", "/cron/api/schedule/validate", Schedule)]
    public async Task Missing_csrf_header_is_400_and_changes_nothing(string method, string url, string? body)
    {
        await using var host = await DashboardTestHost.StartAsync();

        using var response = await host.SendAsync(new HttpMethod(method), url, body, csrfHeader: false);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal(400, (await DashboardTestHost.ReadJsonAsync(response)).GetProperty("status").GetInt32());
        AssertUnchanged(host);
    }

    [Fact]
    public async Task Put_with_another_content_type_is_415()
    {
        await using var host = await DashboardTestHost.StartAsync();

        using var response = await host.SendAsync(HttpMethod.Put, Job + "/schedule", Schedule, contentType: "text/plain");

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        AssertUnchanged(host);
    }

    [Theory]
    [MemberData(nameof(Mutations))]
    public async Task ReadOnly_refuses_mutations(string method, string url, string? body)
    {
        await using var host = await DashboardTestHost.StartAsync(new() { Options = o => o.ReadOnly = true });

        using var response = await host.SendAsync(new HttpMethod(method), url, body);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        AssertUnchanged(host);
    }

    [Fact]
    public async Task Disabled_edits_refuse_only_the_schedule()
    {
        await using var host = await DashboardTestHost.StartAsync(new() { Options = o => o.AllowScheduleEdits = false });

        using var put = await host.SendAsync(HttpMethod.Put, Job + "/schedule", Schedule);
        using var pause = await host.SendAsync(HttpMethod.Post, Job + "/pause");

        Assert.Equal(HttpStatusCode.Forbidden, put.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, pause.StatusCode);
        Assert.False(host.Monitor.GetJob(DashboardTestHost.JobName)!.ScheduleOverridden);
    }

    [Theory]
    [InlineData("/cron/")]
    [InlineData("/cron/assets/app.js")]
    [InlineData("/cron/assets/app.css")]
    public async Task Ui_responses_have_security_headers(string url)
    {
        await using var host = await DashboardTestHost.StartAsync();

        using var response = await host.GetAsync(url);

        Assert.Equal(
            "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'self'",
            response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
    }

    [Theory]
    [InlineData("/cron/api/config")]
    [InlineData("/cron/api/jobs")]
    [InlineData("/cron/api/jobs/unknown")]
    public async Task Api_responses_are_not_stored(string url)
    {
        await using var host = await DashboardTestHost.StartAsync();

        using var response = await host.GetAsync(url);

        Assert.True(response.Headers.CacheControl!.NoStore);
    }

    private static void AssertUnchanged(DashboardTestHost host)
    {
        var job = host.Monitor.GetJob(DashboardTestHost.JobName)!;

        Assert.False(job.IsPaused);
        Assert.False(job.IsRunning);
        Assert.False(job.ScheduleOverridden);
        Assert.Equal(0, job.TotalRuns);
    }
}
