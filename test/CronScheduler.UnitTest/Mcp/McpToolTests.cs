using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Monitoring;
using CronScheduler.Extensions.Scheduler;
using CronScheduler.Mcp;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

using Moq;

using Xunit;

using static CronScheduler.UnitTest.Mcp.McpTestHost;

namespace CronScheduler.UnitTest.Mcp;

public class McpToolTests
{
    private const string Secret = "password=hunter2";

    private static readonly string[] ReadTools =
    {
        "get_job", "get_job_runs", "get_next_occurrences", "list_jobs", "list_startup_jobs", "validate_schedule"
    };

    private static readonly string[] ActionTools = { "pause_job", "resume_job", "trigger_job" };

    [Theory]
    [InlineData(false, false, 9)]
    [InlineData(true, false, 6)]
    [InlineData(false, true, 10)]
    [InlineData(true, true, 6)]
    public async Task Tool_list_follows_the_options(bool readOnly, bool allowEdits, int count)
    {
        await using var host = await StartAsync(new()
        {
            Options = o =>
            {
                o.ReadOnly = readOnly;
                o.AllowScheduleEdits = allowEdits;
            }
        });
        await using var client = await host.ConnectAsync();

        var tools = await client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        var expected = ReadTools
            .Concat(readOnly ? Array.Empty<string>() : ActionTools)
            .Concat(allowEdits && !readOnly ? new[] { "update_job_schedule" } : Array.Empty<string>())
            .OrderBy(n => n, StringComparer.Ordinal);

        Assert.Equal(count, tools.Count);
        Assert.Equal(expected, tools.Select(t => t.Name).OrderBy(n => n, StringComparer.Ordinal));
    }

    [Fact]
    public async Task Tools_carry_annotations_and_the_server_identifies_itself()
    {
        await using var host = await StartAsync(new() { Options = o => o.AllowScheduleEdits = true });
        await using var client = await host.ConnectAsync();

        var tools = await client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        foreach (var tool in tools)
        {
            var annotations = tool.ProtocolTool.Annotations!;
            Assert.Equal(ReadTools.Contains(tool.Name), annotations.ReadOnlyHint);
            Assert.Equal(tool.Name is "trigger_job" or "update_job_schedule", annotations.DestructiveHint);
            Assert.Equal(tool.Name != "trigger_job", annotations.IdempotentHint);
            Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        }

        Assert.Equal("cronscheduler", client.ServerInfo!.Name);
        Assert.False(string.IsNullOrEmpty(client.ServerInfo!.Version));
        Assert.Contains("list_jobs", client.ServerInstructions!);
    }

    [Fact]
    public async Task Trigger_runs_a_job_and_the_read_tools_reflect_it()
    {
        await using var host = await StartAsync();
        await using var client = await host.ConnectAsync();
        host.Job.Release();

        var trigger = await CallJsonAsync(client, "trigger_job", ("name", JobName));
        Assert.True(trigger.GetProperty("accepted").GetBoolean());
        await WaitForRunsAsync(host, 1);

        var job = Assert.Single((await CallJsonAsync(client, "list_jobs")).EnumerateArray());
        Assert.Equal(JobName, job.GetProperty("name").GetString());
        Assert.Equal(1, job.GetProperty("totalRuns").GetInt64());
        Assert.Equal("Succeeded", job.GetProperty("lastRun").GetProperty("status").GetString());

        var run = Assert.Single((await CallJsonAsync(client, "get_job_runs", ("name", JobName))).EnumerateArray());
        Assert.Equal("Succeeded", run.GetProperty("status").GetString());
        Assert.Equal("Manual", run.GetProperty("trigger").GetString());
    }

    [Theory]
    [InlineData(2, null, 2)]
    [InlineData(2, 1, 1)]
    [InlineData(2, 2, 2)]
    [InlineData(2, 50, 2)]
    [InlineData(20, null, 3)]
    public async Task Job_runs_are_limited(int maxRuns, int? limit, int expected)
    {
        await using var host = await StartAsync(new() { Options = o => o.MaxRuns = maxRuns });
        await using var client = await host.ConnectAsync();
        host.Job.Release();

        for (var i = 1; i <= 3; i++)
        {
            await CallJsonAsync(client, "trigger_job", ("name", JobName));
            await WaitForRunsAsync(host, i);
        }

        var arguments = limit == null
            ? new (string, object?)[] { ("name", JobName) }
            : new (string, object?)[] { ("name", JobName), ("limit", limit) };
        var runs = await CallJsonAsync(client, "get_job_runs", arguments);

        Assert.Equal(expected, runs.GetArrayLength());
        Assert.Equal(host.Monitor.GetRuns(JobName)[0].RunId, runs[0].GetProperty("runId").GetString());
    }

    [Fact]
    public async Task Pause_and_resume_change_the_job()
    {
        await using var host = await StartAsync();
        await using var client = await host.ConnectAsync();

        var paused = await CallJsonAsync(client, "pause_job", ("name", JobName));
        Assert.Equal(JobName, paused.GetProperty("jobName").GetString());
        Assert.True(paused.GetProperty("isPaused").GetBoolean());
        Assert.True((await CallJsonAsync(client, "get_job", ("name", JobName))).GetProperty("isPaused").GetBoolean());

        var resumed = await CallJsonAsync(client, "resume_job", ("name", JobName));
        Assert.False(resumed.GetProperty("isPaused").GetBoolean());
        Assert.False((await CallJsonAsync(client, "get_job", ("name", JobName))).GetProperty("isPaused").GetBoolean());
    }

    [Fact]
    public async Task Update_changes_the_schedule_and_a_bad_one_is_an_error()
    {
        await using var host = await StartAsync(new() { Options = o => o.AllowScheduleEdits = true });
        await using var client = await host.ConnectAsync();

        var update = await CallJsonAsync(client, "update_job_schedule", ("name", JobName), ("cronSchedule", "*/5 * * * *"));
        Assert.True(update.GetProperty("succeeded").GetBoolean());
        var job = await CallJsonAsync(client, "get_job", ("name", JobName));
        Assert.Equal("*/5 * * * *", job.GetProperty("cronSchedule").GetString());

        var bad = await CallAsync(client, "update_job_schedule", ("name", JobName), ("cronSchedule", "not a cron"));
        var expected = host.Services.GetRequiredService<IScheduleEditor>().Validate("not a cron", null).Error;

        Assert.True(bad.IsError);
        Assert.Equal(expected, Text(bad));
        Assert.Equal("*/5 * * * *", host.Monitor.GetJob(JobName)!.CronSchedule);
    }

    [Fact]
    public async Task Update_without_a_zone_keeps_the_zone_of_the_job()
    {
        // neither UTC nor the zone of the host, so a fallback to either is seen.
        var zone = new[] { "Pacific/Kiritimati", "Asia/Kathmandu" }.First(id => id != TimeZoneInfo.Local.Id);
        await using var host = await StartAsync(new() { Options = o => o.AllowScheduleEdits = true });
        await using var client = await host.ConnectAsync();
        await CallJsonAsync(client, "update_job_schedule", ("name", JobName), ("cronSchedule", "0 1 * * *"), ("cronTimeZone", zone));

        var update = await CallJsonAsync(client, "update_job_schedule", ("name", JobName), ("cronSchedule", "0 12 * * *"));

        Assert.Equal(zone, update.GetProperty("cronTimeZone").GetString());
        Assert.Equal(zone, (await CallJsonAsync(client, "get_job", ("name", JobName))).GetProperty("cronTimeZone").GetString());
    }

    [Fact]
    public async Task Occurrences_validation_and_startup_jobs_are_reported()
    {
        await using var host = await StartAsync();
        await using var client = await host.ConnectAsync();

        Assert.Equal(5, (await CallJsonAsync(client, "get_next_occurrences", ("name", JobName))).GetArrayLength());
        Assert.Equal(100, (await CallJsonAsync(client, "get_next_occurrences", ("name", JobName), ("count", 100))).GetArrayLength());

        var valid = await CallJsonAsync(client, "validate_schedule", ("cronSchedule", "0 * * * *"), ("cronTimeZone", "UTC"), ("count", 1));
        Assert.True(valid.GetProperty("succeeded").GetBoolean());
        Assert.Equal(1, valid.GetProperty("nextOccurrences").GetArrayLength());

        var invalid = await CallJsonAsync(client, "validate_schedule", ("cronSchedule", "nope"));
        Assert.False(invalid.GetProperty("succeeded").GetBoolean());
        Assert.Equal(JsonValueKind.String, invalid.GetProperty("error").ValueKind);

        Assert.Equal(0, (await CallJsonAsync(client, "list_startup_jobs")).GetArrayLength());
    }

    [Theory]
    [InlineData("get_job")]
    [InlineData("get_job_runs")]
    [InlineData("get_next_occurrences")]
    [InlineData("trigger_job")]
    [InlineData("pause_job")]
    [InlineData("resume_job")]
    [InlineData("update_job_schedule")]
    public async Task Unknown_job_is_a_tool_error(string tool)
    {
        await using var host = await StartAsync(new() { Options = o => o.AllowScheduleEdits = true });
        await using var client = await host.ConnectAsync();

        var result = await CallAsync(client, tool, ("name", "nope"), ("cronSchedule", "* * * * *"));

        Assert.True(result.IsError);
        Assert.Equal("Unknown job 'nope'. Call list_jobs to see job names.", Text(result));
    }

    [Theory]
    [InlineData("get_next_occurrences", "count", 0, "count must be from 1 to 100.")]
    [InlineData("get_next_occurrences", "count", 101, "count must be from 1 to 100.")]
    [InlineData("validate_schedule", "count", 0, "count must be from 1 to 100.")]
    [InlineData("validate_schedule", "count", 101, "count must be from 1 to 100.")]
    [InlineData("get_job_runs", "limit", 0, "limit must be at least 1.")]
    public async Task Out_of_range_numbers_are_tool_errors(string tool, string argument, int value, string message)
    {
        await using var host = await StartAsync();
        await using var client = await host.ConnectAsync();

        var result = await CallAsync(client, tool, ("name", JobName), ("cronSchedule", "* * * * *"), (argument, value));

        Assert.True(result.IsError);
        Assert.Equal(message, Text(result));
    }

    [Fact]
    public async Task A_failing_tool_does_not_return_the_exception()
    {
        var monitor = new Mock<ISchedulerMonitor>();
        monitor.Setup(m => m.GetJobs()).Throws(new InvalidOperationException(Secret));
        await using var host = await StartAsync(new() { Services = s => s.AddSingleton(monitor.Object) });
        await using var client = await host.ConnectAsync();

        var result = await CallAsync(client, "list_jobs");

        AssertFailed("list_jobs", result);
    }

    [Fact]
    public async Task A_failing_trigger_does_not_return_the_exception()
    {
        var control = new Mock<ISchedulerControl>();
        control.Setup(c => c.TriggerAsync(JobName, It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException(Secret));
        await using var host = await StartAsync(new() { Services = s => s.AddSingleton(control.Object) });
        await using var client = await host.ConnectAsync();

        var result = await CallAsync(client, "trigger_job", ("name", JobName));

        AssertFailed("trigger_job", result);
    }

    [Theory]
    [InlineData("pause_job")]
    [InlineData("resume_job")]
    public async Task A_job_that_is_not_scheduled_cannot_be_paused_or_resumed(string tool)
    {
        // Pause and Resume answer false for a job that the monitor knows.
        var control = new Mock<ISchedulerControl>();
        control.Setup(c => c.Pause(JobName)).Returns(false);
        control.Setup(c => c.Resume(JobName)).Returns(false);
        await using var host = await StartAsync(new() { Services = s => s.AddSingleton(control.Object) });
        await using var client = await host.ConnectAsync();
        Assert.NotNull(host.Monitor.GetJob(JobName));

        var result = await CallAsync(client, tool, ("name", JobName));

        Assert.True(result.IsError);
        Assert.Equal($"Job '{JobName}' is not scheduled, so it cannot be paused or resumed.", Text(result));
    }

    [Fact]
    public async Task Tools_are_available_on_a_server_of_the_application()
    {
        await using var host = await StartAsync(new() { CustomServer = true });
        await using var client = await host.ConnectAsync();

        var tools = await client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(9, tools.Count);
        Assert.Single((await CallJsonAsync(client, "list_jobs")).EnumerateArray());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task MaxRuns_is_validated(int maxRuns)
    {
        await using var host = await StartAsync(new() { Options = o => o.MaxRuns = maxRuns });

        Assert.Throws<OptionsValidationException>(
            () => host.Services.GetRequiredService<IOptions<CronSchedulerMcpOptions>>().Value);
    }

    private static void AssertFailed(string tool, CallToolResult result)
    {
        Assert.True(result.IsError);
        var text = Text(result);
        Assert.DoesNotContain(Secret, text);
        Assert.Equal($"The tool '{tool}' failed. See the application log.", text);
    }

    private static async Task WaitForRunsAsync(McpTestHost host, long count)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (host.Monitor.GetRuns(JobName).Count(r => r.Status == JobRunStatus.Succeeded) < count
            || host.Monitor.GetJob(JobName)!.IsRunning)
        {
            Assert.True(DateTime.UtcNow < deadline, "The run did not finish.");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }
}
