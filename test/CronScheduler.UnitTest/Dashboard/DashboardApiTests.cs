using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;

using CronScheduler.Dashboard;
using CronScheduler.UnitTest.TestJobs;

using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace CronScheduler.UnitTest.Dashboard;

public class DashboardApiTests
{
    private const string Job = "/cron/api/jobs/report%20job";

    [Fact]
    public async Task Jobs_and_job_return_camel_case_snapshots()
    {
        await using var host = await DashboardTestHost.StartAsync();

        var jobs = await host.GetJsonAsync("/cron/api/jobs");
        var job = await host.GetJsonAsync(Job);

        Assert.Equal(DashboardTestHost.JobName, jobs.EnumerateArray().Single().GetProperty("name").GetString());
        Assert.Equal("0 0 1 1 *", job.GetProperty("cronSchedule").GetString());
        Assert.Equal("Skip", job.GetProperty("overlapPolicy").GetString());
        Assert.True(job.GetProperty("nextRunTime").TryGetDateTimeOffset(out _));
    }

    [Theory]
    [InlineData("GET", "/cron/api/jobs/unknown", null)]
    [InlineData("GET", "/cron/api/jobs/unknown/runs", null)]
    [InlineData("GET", "/cron/api/jobs/unknown/occurrences", null)]
    [InlineData("POST", "/cron/api/jobs/unknown/trigger", null)]
    [InlineData("POST", "/cron/api/jobs/unknown/pause", null)]
    [InlineData("POST", "/cron/api/jobs/unknown/resume", null)]
    [InlineData("PUT", "/cron/api/jobs/unknown/schedule", "{\"cronSchedule\":\"* * * * *\"}")]
    public async Task Unknown_job_is_404(string method, string url, string? body)
    {
        await using var host = await DashboardTestHost.StartAsync();

        using var response = await host.SendAsync(new HttpMethod(method), url, body);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Trigger_reports_acceptance_and_runs_lists_the_run()
    {
        await using var host = await DashboardTestHost.StartAsync();

        using var first = await host.SendAsync(HttpMethod.Post, Job + "/trigger");
        using var second = await host.SendAsync(HttpMethod.Post, Job + "/trigger");

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.True((await DashboardTestHost.ReadJsonAsync(first)).GetProperty("accepted").GetBoolean());

        // the first run is held by the job, so the overlap policy rejects the second.
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.False((await DashboardTestHost.ReadJsonAsync(second)).GetProperty("accepted").GetBoolean());

        host.Job.Release();
        await SchedulerHarness.UntilAsync(
            () => host.Monitor.GetJob(DashboardTestHost.JobName) is { IsRunning: false, TotalRuns: 1 },
            "the run");

        var run = (await host.GetJsonAsync(Job + "/runs")).EnumerateArray().Single();
        Assert.Equal("Succeeded", run.GetProperty("status").GetString());
        Assert.Equal("Manual", run.GetProperty("trigger").GetString());
        Assert.Equal(DashboardTestHost.JobName, run.GetProperty("jobName").GetString());
    }

    [Fact]
    public async Task Pause_and_resume_are_204()
    {
        await using var host = await DashboardTestHost.StartAsync();

        using var pause = await host.SendAsync(HttpMethod.Post, Job + "/pause");
        Assert.Equal(HttpStatusCode.NoContent, pause.StatusCode);
        Assert.True((await host.GetJsonAsync(Job)).GetProperty("isPaused").GetBoolean());

        using var resume = await host.SendAsync(HttpMethod.Post, Job + "/resume");
        Assert.Equal(HttpStatusCode.NoContent, resume.StatusCode);
        Assert.False((await host.GetJsonAsync(Job)).GetProperty("isPaused").GetBoolean());
    }

    [Theory]
    [InlineData("", 5)]
    [InlineData("?count=1", 1)]
    [InlineData("?count=100", 100)]
    public async Task Occurrences_returns_dates(string query, int expected)
    {
        await using var host = await DashboardTestHost.StartAsync();

        var dates = await host.GetJsonAsync(Job + "/occurrences" + query);

        Assert.Equal(expected, dates.GetArrayLength());
        Assert.All(dates.EnumerateArray().ToArray(), d => Assert.True(d.TryGetDateTimeOffset(out _)));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("101")]
    [InlineData("x")]
    public async Task Occurrences_count_out_of_range_is_400(string count)
    {
        await using var host = await DashboardTestHost.StartAsync();

        using var response = await host.GetAsync(Job + "/occurrences?count=" + count);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Startup_jobs_is_an_array()
    {
        await using var host = await DashboardTestHost.StartAsync();

        Assert.Equal(JsonValueKind.Array, (await host.GetJsonAsync("/cron/api/startup-jobs")).ValueKind);
    }

    [Fact]
    public async Task Config_reports_the_options_and_version()
    {
        await using var host = await DashboardTestHost.StartAsync(new()
        {
            Options = o =>
            {
                o.Title = "Jobs";
                o.ReadOnly = true;
                o.AllowScheduleEdits = false;
                o.RefreshIntervalSeconds = 30;
            }
        });

        var config = await host.GetJsonAsync("/cron/api/config");

        Assert.Equal("Jobs", config.GetProperty("title").GetString());
        Assert.True(config.GetProperty("readOnly").GetBoolean());
        Assert.False(config.GetProperty("allowScheduleEdits").GetBoolean());
        Assert.Equal(30, config.GetProperty("refreshIntervalSeconds").GetInt32());
        Assert.Equal(
            typeof(CronSchedulerDashboardOptions).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion,
            config.GetProperty("version").GetString());
    }

    [Theory]
    [InlineData("{\"cronSchedule\":\"*/5 * * * *\"}", true, 5)]
    [InlineData("{\"cronSchedule\":\"*/5 * * * *\",\"cronTimeZone\":\"UTC\",\"count\":2}", true, 2)]
    [InlineData("{\"cronSchedule\":\"nope\"}", false, 0)]
    public async Task Validate_returns_the_result(string body, bool succeeded, int occurrences)
    {
        await using var host = await DashboardTestHost.StartAsync();

        using var response = await host.SendAsync(HttpMethod.Post, "/cron/api/schedule/validate", body);
        var result = await DashboardTestHost.ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(succeeded, result.GetProperty("succeeded").GetBoolean());
        Assert.Equal(occurrences, result.GetProperty("nextOccurrences").GetArrayLength());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData("{\"cronSchedule\":\"* * * * *\",\"count\":0}")]
    [InlineData("{\"cronSchedule\":\"* * * * *\",\"count\":101}")]
    public async Task Validate_bad_request_is_400(string? body)
    {
        await using var host = await DashboardTestHost.StartAsync();

        using var response = await host.SendAsync(HttpMethod.Post, "/cron/api/schedule/validate", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Put_schedule_changes_the_job()
    {
        await using var host = await DashboardTestHost.StartAsync();

        using var response = await host.SendAsync(HttpMethod.Put, Job + "/schedule", "{\"cronSchedule\":\"*/5 * * * *\",\"cronTimeZone\":\"UTC\"}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True((await DashboardTestHost.ReadJsonAsync(response)).GetProperty("succeeded").GetBoolean());
        Assert.Equal("*/5 * * * *", (await host.GetJsonAsync(Job)).GetProperty("cronSchedule").GetString());
    }

    [Fact]
    public async Task Put_without_a_zone_keeps_the_zone_of_the_job()
    {
        // neither UTC nor the zone of the host, so a fallback to either is seen.
        var zone = new[] { "Pacific/Kiritimati", "Asia/Kathmandu" }.First(id => id != TimeZoneInfo.Local.Id);
        await using var host = await DashboardTestHost.StartAsync();
        using var setup = await host.SendAsync(
            HttpMethod.Put, Job + "/schedule", $"{{\"cronSchedule\":\"0 1 * * *\",\"cronTimeZone\":\"{zone}\"}}");
        setup.EnsureSuccessStatusCode();

        using var response = await host.SendAsync(HttpMethod.Put, Job + "/schedule", "{\"cronSchedule\":\"0 12 * * *\"}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(zone, (await DashboardTestHost.ReadJsonAsync(response)).GetProperty("cronTimeZone").GetString());
        Assert.Equal(zone, (await host.GetJsonAsync(Job)).GetProperty("cronTimeZone").GetString());

        using var validation = await host.SendAsync(
            HttpMethod.Post, "/cron/api/schedule/validate", $"{{\"cronSchedule\":\"0 12 * * *\",\"cronTimeZone\":\"{zone}\"}}");

        Assert.Equal(zone, (await DashboardTestHost.ReadJsonAsync(validation)).GetProperty("cronTimeZone").GetString());
    }

    [Fact]
    public async Task Put_invalid_schedule_is_400_with_the_result()
    {
        await using var host = await DashboardTestHost.StartAsync();

        using var response = await host.SendAsync(HttpMethod.Put, Job + "/schedule", "{\"cronSchedule\":\"nope\"}");
        var result = await DashboardTestHost.ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(result.GetProperty("succeeded").GetBoolean());
        Assert.False(string.IsNullOrEmpty(result.GetProperty("error").GetString()));
    }
}
