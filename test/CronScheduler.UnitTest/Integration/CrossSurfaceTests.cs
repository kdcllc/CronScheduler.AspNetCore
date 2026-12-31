using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

using Microsoft.Extensions.Diagnostics.HealthChecks;

using ModelContextProtocol.Protocol;

using Xunit;

namespace CronScheduler.UnitTest.Integration;

public class CrossSurfaceTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Both_Surfaces_Reject_Anonymous_Requests(bool fallbackPolicy)
    {
        await using var host = await IntegrationHost.StartAsync(fallbackPolicy);

        using var dashboard = await host.SendAsync(HttpMethod.Get, "/cron/api/jobs", authenticated: false);
        using var mcp = await host.SendAsync(HttpMethod.Post, "/mcp", "{}", authenticated: false);

        Assert.Equal(HttpStatusCode.Unauthorized, dashboard.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, mcp.StatusCode);
    }

    [Fact]
    public async Task Advance_Wakes_The_Sleeping_Scheduler_Loop()
    {
        await using var host = await IntegrationHost.StartAsync();
        await host.Time.LoopSleepingAsync();

        // due in 10 seconds, without a wake: the loop still sleeps toward its 30 second limit.
        host.Wrapper(IntegrationHost.Scheduled).NextRunTime = host.Time.GetUtcNow().AddSeconds(10);
        host.Advance(TimeSpan.FromSeconds(10));

        await host.ScheduledJob.StartedAsync().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Failing_Runs_Agree_Across_Dashboard_Mcp_And_Health()
    {
        await using var host = await IntegrationHost.StartAsync();
        const string Job = IntegrationHost.Failing;
        host.FailingJob.Fail = true;

        for (var i = 0; i < 3; i++)
        {
            var triggered = await host.DashboardAsync(HttpMethod.Post, $"/cron/api/jobs/{Job}/trigger");
            Assert.True(triggered.GetProperty("accepted").GetBoolean());
            await host.RunsCompletedAsync();
        }

        var dashboardRuns = (await host.DashboardAsync(HttpMethod.Get, $"/cron/api/jobs/{Job}/runs")).EnumerateArray().ToArray();
        var mcpRuns = (await host.ToolAsync("get_job_runs", ("name", Job))).EnumerateArray().ToArray();

        Assert.Equal(3, dashboardRuns.Length);
        Assert.All(dashboardRuns, r => Assert.Equal("Failed", r.GetProperty("status").GetString()));
        Assert.All(mcpRuns, r => Assert.Equal("Failed", r.GetProperty("status").GetString()));

        var ids = dashboardRuns.Select(r => r.GetProperty("runId").GetString()).ToArray();
        Assert.Equal(3, ids.Distinct().Count());
        Assert.Equal(ids, mcpRuns.Select(r => r.GetProperty("runId").GetString()).ToArray());

        var dashboardJob = await host.DashboardAsync(HttpMethod.Get, $"/cron/api/jobs/{Job}");
        var mcpJob = await host.ToolAsync("get_job", ("name", Job));
        Assert.Equal(3, dashboardJob.GetProperty("consecutiveFailures").GetInt32());
        Assert.Equal(3, mcpJob.GetProperty("consecutiveFailures").GetInt32());

        var unhealthy = (await host.HealthAsync()).Entries["cronscheduler"];
        Assert.Equal(HealthStatus.Unhealthy, unhealthy.Status);
        Assert.Equal(Job, Assert.Single(unhealthy.Data).Key);
        Assert.Equal(3, unhealthy.Data[Job]);

        host.FailingJob.Fail = false;
        await host.ToolAsync("trigger_job", ("name", Job));
        await host.RunsCompletedAsync();

        var healthy = (await host.HealthAsync()).Entries["cronscheduler"];
        Assert.Equal(HealthStatus.Healthy, healthy.Status);
        Assert.Empty(healthy.Data);
    }

    [Fact]
    public async Task Pause_Via_Mcp_And_Resume_Via_Dashboard_Are_Seen_By_The_Other()
    {
        await using var host = await IntegrationHost.StartAsync();
        const string Job = IntegrationHost.Scheduled;

        await host.ToolAsync("pause_job", ("name", Job));

        var paused = await host.DashboardAsync(HttpMethod.Get, $"/cron/api/jobs/{Job}");
        Assert.True(paused.GetProperty("isPaused").GetBoolean());

        await host.DashboardAsync(HttpMethod.Post, $"/cron/api/jobs/{Job}/resume");

        var resumed = await host.ToolAsync("get_job", ("name", Job));
        Assert.False(resumed.GetProperty("isPaused").GetBoolean());
    }

    [Fact]
    public async Task Schedule_Edit_Via_Dashboard_Is_Seen_By_Mcp_And_Runs_The_Job()
    {
        await using var host = await IntegrationHost.StartAsync();
        const string Job = IntegrationHost.Scheduled;
        var now = host.Time.GetUtcNow();

        var before = await host.ToolAsync("get_job", ("name", Job));
        Assert.False(before.GetProperty("scheduleOverridden").GetBoolean());

        // second 45 of every minute, 15 seconds from now.
        await host.DashboardAsync(HttpMethod.Put, $"/cron/api/jobs/{Job}/schedule", "{\"cronSchedule\":\"45 * * * * *\",\"cronTimeZone\":\"UTC\"}");

        var occurrences = await host.ToolAsync("get_next_occurrences", ("name", Job), ("count", 3));
        Assert.Equal(
            new[] { now.AddSeconds(15), now.AddSeconds(75), now.AddSeconds(135) },
            occurrences.EnumerateArray().Select(o => o.GetDateTimeOffset()).ToArray());

        var after = await host.ToolAsync("get_job", ("name", Job));
        Assert.True(after.GetProperty("scheduleOverridden").GetBoolean());

        host.Advance(TimeSpan.FromSeconds(15));
        await host.ScheduledJob.StartedAsync();
        await host.RunsCompletedAsync();

        var run = Assert.Single((await host.ToolAsync("get_job_runs", ("name", Job))).EnumerateArray());
        Assert.Equal("Cron", run.GetProperty("trigger").GetString());
        Assert.Equal(now.AddSeconds(15), run.GetProperty("scheduledTime").GetDateTimeOffset());
    }

    [Fact]
    public async Task Trigger_While_A_QueueOne_Job_Runs_Shows_A_Pending_Run_On_Both_Surfaces()
    {
        await using var host = await IntegrationHost.StartAsync();
        const string Job = IntegrationHost.Queued;
        var url = $"/cron/api/jobs/{Job}";
        host.QueuedJob.Block();

        await host.DashboardAsync(HttpMethod.Post, url + "/trigger");
        await host.QueuedJob.StartedAsync();

        Assert.False((await host.DashboardAsync(HttpMethod.Get, url)).GetProperty("hasPendingRun").GetBoolean());

        var queued = await host.DashboardAsync(HttpMethod.Post, url + "/trigger");
        Assert.True(queued.GetProperty("accepted").GetBoolean());

        Assert.True((await host.DashboardAsync(HttpMethod.Get, url)).GetProperty("hasPendingRun").GetBoolean());
        Assert.True((await host.ToolAsync("get_job", ("name", Job))).GetProperty("hasPendingRun").GetBoolean());

        host.QueuedJob.Release();
        await host.QueuedJob.StartedAsync();
        await host.RunsCompletedAsync();

        Assert.False((await host.ToolAsync("get_job", ("name", Job))).GetProperty("hasPendingRun").GetBoolean());
    }

    [Fact]
    public async Task Anonymous_Trigger_On_The_Application_Mcp_Server_Is_Refused_Without_A_Run()
    {
        await using var host = await IntegrationHost.StartAsync();
        const string Job = IntegrationHost.Scheduled;
        await using var agent = await host.ConnectMcpAsync("/agent", authenticated: false);

        var result = await host.CallAsync(agent, "trigger_job", ("name", Job));

        Assert.True(result.IsError);
        Assert.StartsWith("Not authorized to call trigger_job.", Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text);

        // an accepted run is tracked before the trigger answers, so the drained history is complete.
        await host.RunsCompletedAsync();
        Assert.Empty((await host.DashboardAsync(HttpMethod.Get, $"/cron/api/jobs/{Job}/runs")).EnumerateArray());
    }

    [Fact]
    public async Task Authenticated_Trigger_On_The_Application_Mcp_Server_Runs_The_Job()
    {
        await using var host = await IntegrationHost.StartAsync();
        const string Job = IntegrationHost.Scheduled;
        await using var agent = await host.ConnectMcpAsync("/agent");

        var triggered = await host.ToolAsync(agent, "trigger_job", ("name", Job));

        Assert.True(triggered.GetProperty("accepted").GetBoolean());
        await host.ScheduledJob.StartedAsync();
        await host.RunsCompletedAsync();
        var run = Assert.Single((await host.DashboardAsync(HttpMethod.Get, $"/cron/api/jobs/{Job}/runs")).EnumerateArray());
        Assert.Equal("Succeeded", run.GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_Job_Named_Dot_Dot_Is_Seen_And_Triggered_Through_The_Dashboard_Query_Routes()
    {
        await using var host = await IntegrationHost.StartAsync();
        const string Job = IntegrationHost.DotDot;

        var names = (await host.DashboardAsync(HttpMethod.Get, "/cron/api/jobs"))
            .EnumerateArray().Select(j => j.GetProperty("name").GetString());
        Assert.Contains(Job, names);
        Assert.Equal(Job, (await host.DashboardAsync(HttpMethod.Get, "/cron/api/job?name=..")).GetProperty("name").GetString());

        var triggered = await host.DashboardAsync(HttpMethod.Post, "/cron/api/job/trigger?name=..");

        Assert.True(triggered.GetProperty("accepted").GetBoolean());
        await host.DotDotJob.StartedAsync();
        await host.RunsCompletedAsync();
        var run = Assert.Single((await host.DashboardAsync(HttpMethod.Get, "/cron/api/job/runs?name=..")).EnumerateArray());
        Assert.Equal("Succeeded", run.GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_Job_Named_Dot_Dot_Is_Seen_By_Mcp_GetJob()
    {
        await using var host = await IntegrationHost.StartAsync();
        const string Job = IntegrationHost.DotDot;

        var job = await host.ToolAsync("get_job", ("name", Job));

        Assert.Equal(Job, job.GetProperty("name").GetString());
        Assert.Equal("0 0 1 1 *", job.GetProperty("cronSchedule").GetString());
    }

    [Fact]
    public async Task A_Job_With_SchedulerOptions_As_Its_Options_Type_Runs_And_Both_Surfaces_Report_It()
    {
        await using var host = await IntegrationHost.StartAsync();
        const string Job = IntegrationHost.Typed;

        // the schedule comes from configuration, through the job's named options.
        Assert.Equal(
            IntegrationHost.TypedSchedule,
            (await host.DashboardAsync(HttpMethod.Get, $"/cron/api/jobs/{Job}")).GetProperty("cronSchedule").GetString());
        Assert.Equal(
            IntegrationHost.TypedSchedule,
            (await host.ToolAsync("get_job", ("name", Job))).GetProperty("cronSchedule").GetString());

        // to the occurrence itself: February 2nd, 00:00 UTC.
        host.Advance(new DateTimeOffset(2026, 2, 2, 0, 0, 0, TimeSpan.Zero) - host.Time.GetUtcNow());
        await host.TypedJob.StartedAsync();
        await host.RunsCompletedAsync();

        var dashboardRun = Assert.Single((await host.DashboardAsync(HttpMethod.Get, $"/cron/api/jobs/{Job}/runs")).EnumerateArray());
        var mcpRun = Assert.Single((await host.ToolAsync("get_job_runs", ("name", Job))).EnumerateArray());
        Assert.Equal("Succeeded", dashboardRun.GetProperty("status").GetString());
        Assert.Equal("Cron", mcpRun.GetProperty("trigger").GetString());
        Assert.Equal(dashboardRun.GetProperty("runId").GetString(), mcpRun.GetProperty("runId").GetString());
    }
}
