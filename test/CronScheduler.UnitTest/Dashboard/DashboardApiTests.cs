using System;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Dashboard;
using CronScheduler.Extensions.Monitoring;
using CronScheduler.Extensions.StartupInitializer;
using CronScheduler.UnitTest.TestJobs;

using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace CronScheduler.UnitTest.Dashboard;

public class DashboardApiTests
{
    private const string Job = "/cron/api/jobs/report%20job";

    public static TheoryData<string, string> QueryRoutes => new()
    {
        { "GET", "/cron/api/job" },
        { "GET", "/cron/api/job/runs" },
        { "GET", "/cron/api/job/occurrences" },
        { "POST", "/cron/api/job/trigger" },
        { "POST", "/cron/api/job/pause" },
        { "POST", "/cron/api/job/resume" },
        { "PUT", "/cron/api/job/schedule" }
    };

    private static string? Body(string method)
    {
        return method == "PUT" ? "{\"cronSchedule\":\"*/5 * * * *\"}" : null;
    }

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
    public async Task Startup_jobs_returns_the_record_fields()
    {
        var before = DateTimeOffset.UtcNow;
        await using var host = await DashboardTestHost.StartAsync(new()
        {
            Services = s =>
            {
                s.AddStartupJob<PassingStartup>();
                s.AddStartupJob<FailingStartup>();
            }
        });

        var records = (await host.GetJsonAsync("/cron/api/startup-jobs")).EnumerateArray().ToArray();

        Assert.Equal(2, records.Length);
        Assert.Equal(typeof(PassingStartup).FullName, records[0].GetProperty("jobType").GetString());
        Assert.Equal("Succeeded", records[0].GetProperty("status").GetString());
        Assert.InRange(records[0].GetProperty("startTime").GetDateTimeOffset(), before, DateTimeOffset.UtcNow);
        Assert.True(TimeSpan.TryParse(records[0].GetProperty("duration").GetString(), CultureInfo.InvariantCulture, out var duration));
        Assert.True(duration >= TimeSpan.Zero);
        Assert.Equal(JsonValueKind.Null, records[0].GetProperty("errorType").ValueKind);
        Assert.Equal(JsonValueKind.Null, records[0].GetProperty("errorMessage").ValueKind);
        Assert.Equal(typeof(FailingStartup).FullName, records[1].GetProperty("jobType").GetString());
        Assert.Equal("Failed", records[1].GetProperty("status").GetString());
        Assert.Equal(typeof(InvalidOperationException).FullName, records[1].GetProperty("errorType").GetString());
        Assert.Equal("startup failed", records[1].GetProperty("errorMessage").GetString());
    }

    [Theory]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("a\\b")]
    [InlineData("a/b")]
    public async Task Query_routes_address_any_job_name(string name)
    {
        await using var host = await DashboardTestHost.StartAsync(new() { ExtraJobs = [name] });
        var query = "?name=" + Uri.EscapeDataString(name);

        Assert.Equal(name, (await host.GetJsonAsync("/cron/api/job" + query)).GetProperty("name").GetString());
        Assert.Equal(2, (await host.GetJsonAsync("/cron/api/job/occurrences" + query + "&count=2")).GetArrayLength());

        using var trigger = await host.SendAsync(HttpMethod.Post, "/cron/api/job/trigger" + query);
        Assert.True((await DashboardTestHost.ReadJsonAsync(trigger)).GetProperty("accepted").GetBoolean());
        await SchedulerHarness.UntilAsync(() => host.Monitor.GetJob(name) is { IsRunning: true }, "the run");

        var run = (await host.GetJsonAsync("/cron/api/job/runs" + query)).EnumerateArray().Single();
        Assert.Equal(name, run.GetProperty("jobName").GetString());

        using var pause = await host.SendAsync(HttpMethod.Post, "/cron/api/job/pause" + query);
        Assert.Equal(HttpStatusCode.NoContent, pause.StatusCode);
        Assert.True(host.Monitor.GetJob(name)!.IsPaused);

        using var resume = await host.SendAsync(HttpMethod.Post, "/cron/api/job/resume" + query);
        Assert.Equal(HttpStatusCode.NoContent, resume.StatusCode);
        Assert.False(host.Monitor.GetJob(name)!.IsPaused);

        using var put = await host.SendAsync(HttpMethod.Put, "/cron/api/job/schedule" + query, "{\"cronSchedule\":\"*/5 * * * *\"}");
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        Assert.Equal("*/5 * * * *", host.Monitor.GetJob(name)!.CronSchedule);

        // only the addressed job changed.
        Assert.Equal("0 0 1 1 *", host.Monitor.GetJob(DashboardTestHost.JobName)!.CronSchedule);
    }

    [Theory]
    [MemberData(nameof(QueryRoutes))]
    public async Task Query_route_without_a_name_is_400(string method, string path)
    {
        await using var host = await DashboardTestHost.StartAsync();

        foreach (var query in new[] { string.Empty, "?name=" })
        {
            using var response = await host.SendAsync(new HttpMethod(method), path + query, Body(method));

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains("'name'", (await DashboardTestHost.ReadJsonAsync(response)).GetProperty("detail").GetString());
        }
    }

    [Theory]
    [MemberData(nameof(QueryRoutes))]
    public async Task Query_route_unknown_job_is_404(string method, string path)
    {
        await using var host = await DashboardTestHost.StartAsync();

        using var response = await host.SendAsync(new HttpMethod(method), path + "?name=unknown", Body(method));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("POST", "/cron/api/job/trigger", false)]
    [InlineData("POST", "/cron/api/job/pause", false)]
    [InlineData("POST", "/cron/api/job/resume", false)]
    [InlineData("PUT", "/cron/api/job/schedule", false)]
    [InlineData("POST", "/cron/api/job/trigger", true)]
    [InlineData("POST", "/cron/api/job/pause", true)]
    [InlineData("POST", "/cron/api/job/resume", true)]
    [InlineData("PUT", "/cron/api/job/schedule", true)]
    public async Task Query_mutations_need_the_csrf_header_and_a_writable_dashboard(string method, string path, bool readOnly)
    {
        await using var host = await DashboardTestHost.StartAsync(new() { Options = o => o.ReadOnly = readOnly });
        var url = path + "?name=" + Uri.EscapeDataString(DashboardTestHost.JobName);

        using var response = await host.SendAsync(new HttpMethod(method), url, Body(method), csrfHeader: readOnly);

        Assert.Equal(readOnly ? HttpStatusCode.Forbidden : HttpStatusCode.BadRequest, response.StatusCode);
        var job = host.Monitor.GetJob(DashboardTestHost.JobName)!;
        Assert.False(job.IsPaused);
        Assert.Equal("0 0 1 1 *", job.CronSchedule);
        Assert.Empty(host.Monitor.GetRuns(job.Name));
    }

    [Fact]
    public async Task Query_schedule_edit_is_403_when_edits_are_disabled()
    {
        await using var host = await DashboardTestHost.StartAsync(new() { Options = o => o.AllowScheduleEdits = false });

        using var response = await host.SendAsync(
            HttpMethod.Put, "/cron/api/job/schedule?name=report%20job", "{\"cronSchedule\":\"*/5 * * * *\"}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("0 0 1 1 *", host.Monitor.GetJob(DashboardTestHost.JobName)!.CronSchedule);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Config_reports_exception_detail_capture(bool capture)
    {
        await using var host = await DashboardTestHost.StartAsync(new()
        {
            Services = s => s.Configure<SchedulerMonitorOptions>(o => o.CaptureExceptionDetails = capture)
        });

        var config = await host.GetJsonAsync("/cron/api/config");

        Assert.Equal(capture, config.GetProperty("captureExceptionDetails").GetBoolean());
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

    private sealed class PassingStartup : IStartupJob
    {
        public Task ExecuteAsync(CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }
    }

    private sealed class FailingStartup : IStartupJob
    {
        public Task ExecuteAsync(CancellationToken cancellationToken = default)
        {
            throw new InvalidOperationException("startup failed");
        }
    }
}
