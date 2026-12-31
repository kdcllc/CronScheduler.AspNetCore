using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

using Microsoft.Extensions.Diagnostics.HealthChecks;

using Xunit;

namespace CronScheduler.UnitTest.Integration;

public class CrossSurfaceTests
{
    [Fact]
    public async Task Both_Surfaces_Reject_Anonymous_Requests()
    {
        await using var host = await IntegrationHost.StartAsync();

        using var dashboard = await host.SendAsync(HttpMethod.Get, "/cron/api/jobs", authenticated: false);
        using var mcp = await host.SendAsync(HttpMethod.Post, "/mcp", "{}", authenticated: false);

        Assert.Equal(HttpStatusCode.Unauthorized, dashboard.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, mcp.StatusCode);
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

        // second 45 of every minute, 15 seconds from now: shorter than the idle sleep of the loop.
        var rescheduled = host.Time.NextTimerAsync(TimeSpan.FromSeconds(15));
        await host.DashboardAsync(HttpMethod.Put, $"/cron/api/jobs/{Job}/schedule", "{\"cronSchedule\":\"45 * * * * *\",\"cronTimeZone\":\"UTC\"}");

        var occurrences = await host.ToolAsync("get_next_occurrences", ("name", Job), ("count", 3));
        Assert.Equal(
            new[] { now.AddSeconds(15), now.AddSeconds(75), now.AddSeconds(135) },
            occurrences.EnumerateArray().Select(o => o.GetDateTimeOffset()).ToArray());

        var after = await host.ToolAsync("get_job", ("name", Job));
        Assert.True(after.GetProperty("scheduleOverridden").GetBoolean());

        await rescheduled;
        host.Time.Advance(TimeSpan.FromSeconds(15));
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
}
