using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

using Microsoft.Data.Sqlite;

using ModelContextProtocol.Protocol;

using Xunit;

namespace CronScheduler.UnitTest.Integration;

/// <summary>Cross-surface tests of the SQLite options store.</summary>
public sealed class StorePersistenceTests : IDisposable
{
    private const string Job = IntegrationHost.Scheduled;
    private const string Configured = "0 0 1 1 *";
    private const string Edited = "0 7 * * *";
    private const string Other = "0 8 * * *";
    private const string Zone = "Asia/Kathmandu";
    private const string SaveFailed = "The schedule could not be saved to the options store. See the application log.";

    private const string FailWrites =
        "CREATE TRIGGER fail_writes BEFORE UPDATE ON CronSchedulerJobs WHEN OLD.JobName = 'report' " +
        "BEGIN SELECT RAISE(ABORT, 'boom-secret'); END;";

    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);

    private readonly string _directory = Directory.CreateTempSubdirectory("cron-integration-").FullName;

    private string Connection => $"Data Source={Path.Combine(_directory, "cronscheduler.db")};Pooling=False";

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public async Task Edits_And_A_Pause_From_Both_Surfaces_Survive_A_Restart()
    {
        await using (var first = await StartAsync(Zone))
        {
            await first.DashboardAsync(HttpMethod.Put, $"/cron/api/job/schedule?name={Job}", Body(Edited));
            await first.ToolAsync("update_job_schedule", ("name", IntegrationHost.Queued), ("cronSchedule", Other));
            await first.ToolAsync("pause_job", ("name", IntegrationHost.Failing));
        }

        // the configured zone differs, so Kathmandu can only come from the store.
        await using var second = await StartAsync("UTC");

        await AssertJobAsync(second, Job, Edited, Zone, paused: false);
        await AssertJobAsync(second, IntegrationHost.Queued, Other, Zone, paused: false);
        await AssertJobAsync(second, IntegrationHost.Failing, Configured, Zone, paused: true);
    }

    [Fact]
    public async Task A_Row_Changed_In_The_Database_Is_Applied_At_The_Next_Poll_Only_With_A_New_Version()
    {
        await using var host = await StartAsync();
        await host.Time.PollerSleepingAsync();

        Sql($"UPDATE CronSchedulerJobs SET CronSchedule = '{Edited}', CronTimeZone = '{Zone}', IsPaused = 1 WHERE JobName = '{Job}'");
        await PollAsync(host);

        await AssertJobAsync(host, Job, Configured, "UTC", paused: false);

        Sql($"UPDATE CronSchedulerJobs SET Version = Version + 1 WHERE JobName = '{Job}'");

        await AssertJobAsync(host, Job, Configured, "UTC", paused: false);

        await PollAsync(host);

        await AssertJobAsync(host, Job, Edited, Zone, paused: true);
    }

    [Fact]
    public async Task The_First_Start_Seeds_A_Row_Per_Job_And_Later_Configuration_Does_Not_Replace_It()
    {
        await using (await StartAsync())
        {
            Assert.Equal(
                $"..|{Configured},flaky|{Configured},queued|{Configured},report|{Configured},typed|{IntegrationHost.TypedSchedule}",
                Sql("SELECT group_concat(Row) FROM (SELECT JobName || '|' || CronSchedule AS Row FROM CronSchedulerJobs ORDER BY JobName)"));
        }

        await using var second = await IntegrationHost.StartAsync(connectionString: Connection, typedSchedule: Other);

        await AssertJobAsync(second, IntegrationHost.Typed, IntegrationHost.TypedSchedule, "UTC", paused: false);
        Assert.Equal(
            IntegrationHost.TypedSchedule,
            Sql($"SELECT CronSchedule FROM CronSchedulerJobs WHERE JobName = '{IntegrationHost.Typed}'"));
    }

    [Fact]
    public async Task A_Failed_Save_Rejects_A_Schedule_Edit_And_Keeps_A_Pause()
    {
        await using var host = await StartAsync();
        await host.Time.PollerSleepingAsync();
        Sql(FailWrites);

        using var response = await host.SendAsync(HttpMethod.Put, $"/cron/api/job/schedule?name={Job}", Body(Edited));
        var error = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(SaveFailed, error, StringComparison.Ordinal);
        Assert.DoesNotContain("boom-secret", error, StringComparison.Ordinal);

        var tool = await host.CallAsync(host.Mcp, "update_job_schedule", ("name", Job), ("cronSchedule", Edited));
        var text = Assert.IsType<TextContentBlock>(Assert.Single(tool.Content)).Text;

        Assert.True(tool.IsError);
        Assert.Contains(SaveFailed, text, StringComparison.Ordinal);
        Assert.DoesNotContain("boom-secret", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Exception", text, StringComparison.Ordinal);
        await AssertJobAsync(host, Job, Configured, "UTC", paused: false);

        await host.ToolAsync("pause_job", ("name", Job));

        await AssertJobAsync(host, Job, Configured, "UTC", paused: true);
        Assert.Equal("0", Sql($"SELECT IsPaused FROM CronSchedulerJobs WHERE JobName = '{Job}'"));

        // another writer changes the schedule of the row, but not its pause flag.
        Sql($"DROP TRIGGER fail_writes; UPDATE CronSchedulerJobs SET CronSchedule = '{Other}', Version = Version + 1 WHERE JobName = '{Job}'; {FailWrites}");
        await PollAsync(host);

        await AssertJobAsync(host, Job, Other, "UTC", paused: true);
    }

    [Fact]
    public async Task Without_A_Store_A_Dashboard_Edit_Is_Lost_On_Restart()
    {
        await using (var first = await IntegrationHost.StartAsync())
        {
            await first.DashboardAsync(HttpMethod.Put, $"/cron/api/job/schedule?name={Job}", Body(Edited));
            await AssertJobAsync(first, Job, Edited, "UTC", paused: false);
        }

        await using var second = await IntegrationHost.StartAsync();

        await AssertJobAsync(second, Job, Configured, "UTC", paused: false);
    }

    [Fact]
    public async Task A_Schedule_Edit_On_One_Instance_Shows_The_Pause_Saved_By_The_Other()
    {
        await using var a = await StartAsync();
        await using var b = await StartAsync();

        await a.ToolAsync("pause_job", ("name", Job));
        await b.DashboardAsync(HttpMethod.Put, $"/cron/api/job/schedule?name={Job}", Body(Edited));

        AssertJob(await b.DashboardAsync(HttpMethod.Get, $"/cron/api/job?name={Job}"), Edited, "UTC", paused: true);
    }

    [Fact]
    public async Task A_Pause_On_One_Instance_Shows_The_Schedule_Saved_By_The_Other()
    {
        await using var a = await StartAsync();
        await using var b = await StartAsync();

        await a.ToolAsync("update_job_schedule", ("name", Job), ("cronSchedule", Edited));
        await b.DashboardAsync(HttpMethod.Post, $"/cron/api/job/pause?name={Job}");

        AssertJob(await b.DashboardAsync(HttpMethod.Get, $"/cron/api/job?name={Job}"), Edited, "UTC", paused: true);
    }

    private static string Body(string cronSchedule)
    {
        return $"{{\"cronSchedule\":\"{cronSchedule}\"}}";
    }

    private static void AssertJob(JsonElement job, string cronSchedule, string zone, bool paused)
    {
        Assert.Equal(cronSchedule, job.GetProperty("cronSchedule").GetString());
        Assert.Equal(zone, job.GetProperty("cronTimeZone").GetString());
        Assert.Equal(paused, job.GetProperty("isPaused").GetBoolean());
    }

    // on both surfaces.
    private static async Task AssertJobAsync(IntegrationHost host, string name, string cronSchedule, string zone, bool paused)
    {
        AssertJob(await host.DashboardAsync(HttpMethod.Get, $"/cron/api/job?name={name}"), cronSchedule, zone, paused);
        AssertJob(await host.ToolAsync("get_job", ("name", name)), cronSchedule, zone, paused);
    }

    private static async Task PollAsync(IntegrationHost host)
    {
        host.Time.Advance(PollInterval);
        await host.Time.PollerSleepingAsync();
    }

    private Task<IntegrationHost> StartAsync(string zone = "UTC")
    {
        return IntegrationHost.StartAsync(connectionString: Connection, zone: zone);
    }

    private string? Sql(string sql)
    {
        using var connection = new SqliteConnection(Connection);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;

        return command.ExecuteScalar()?.ToString();
    }
}
