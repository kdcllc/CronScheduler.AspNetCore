using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

using CronScheduler.Extensions.Monitoring;
using CronScheduler.Storage.EntityFrameworkCore;
using CronScheduler.UnitTest.TestJobs;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace CronScheduler.UnitTest.Storage.Sqlite;

public sealed class SqliteStoreTests : IDisposable
{
    private const string Configured = "0 0 1 1 *";
    private const string Edited = "0 7 * * *";
    private const string Zone = "Asia/Kathmandu";

    private readonly string _directory = Directory.CreateTempSubdirectory("cron-sqlite-").FullName;

    private string DatabasePath => Path.Combine(_directory, "cronscheduler.db");

    private string Connection => $"Data Source={DatabasePath};Pooling=False";

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [Theory]
    [InlineData(null, typeof(ArgumentNullException))]
    [InlineData("", typeof(ArgumentException))]
    [InlineData("  ", typeof(ArgumentException))]
    public void A_Missing_Connection_String_Is_Rejected(string? connectionString, Type expected)
    {
        var services = new ServiceCollection();

        var error = Assert.Throws(expected, () => services.AddScheduler(b => b.UseSqliteStore(connectionString!)));

        Assert.Equal("connectionString", ((ArgumentException)error).ParamName);
    }

    [Fact]
    public async Task A_Host_Creates_The_File_And_Seeds_One_Row_Per_Job()
    {
        Assert.False(File.Exists(DatabasePath));
        await using var h = Host();

        await h.StartAsync();

        Assert.True(File.Exists(DatabasePath));
        Assert.Equal("A,B", Scalar("SELECT group_concat(JobName) FROM (SELECT JobName FROM CronSchedulerJobs ORDER BY JobName)"));
    }

    [Fact]
    public async Task The_Configured_Store_Options_Are_Applied()
    {
        // SQLite has no schemas: the one set here is ignored.
        await using var h = Host(o =>
        {
            o.TableName = "Jobs";
            o.Schema = "cron";
        });

        await h.StartAsync();

        Assert.Equal(2L, Scalar("SELECT COUNT(*) FROM Jobs"));
        Assert.Equal(0L, Scalar("SELECT COUNT(*) FROM sqlite_master WHERE name = 'CronSchedulerJobs'"));
    }

    [Fact]
    public async Task A_Restart_Keeps_The_Edited_Schedule_Zone_And_Pause()
    {
        await using (var first = Host())
        {
            await first.StartAsync();
            var editor = first.Services.GetRequiredService<IScheduleEditor>();

            Assert.True(editor.UpdateSchedule("A", Edited, Zone).Succeeded);
            Assert.True(first.Control.Pause("A"));
        }

        await using var second = Host();
        await second.StartAsync();

        var job = second.Services.GetRequiredService<ISchedulerMonitor>().GetJob("A")!;
        Assert.Equal((Edited, Zone, true), (job.CronSchedule, job.CronTimeZone, job.IsPaused));
        Assert.True(second.Control.IsPaused("A"));
    }

    // the configured schedule of both jobs never occurs during a test.
    private SchedulerHarness Host(Action<CronSchedulerStoreOptions>? configure = null)
    {
        var settings = new Dictionary<string, string?>();

        foreach (var name in new[] { "A", "B" })
        {
            settings[$"SchedulerJobs:{name}:CronSchedule"] = Configured;
            settings[$"SchedulerJobs:{name}:CronTimeZone"] = "UTC";
        }

        return SchedulerHarness.Create(
            s => s.AddScheduler(b =>
            {
                b.AddJob(_ => new ProbeJob("A"), jobName: "A");
                b.AddJob(_ => new ProbeJob("B"), jobName: "B");
                b.UseSqliteStore(Connection, configure);
            }),
            settings);
    }

    private object? Scalar(string sql)
    {
        using var connection = new SqliteConnection(Connection);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;

        return command.ExecuteScalar();
    }
}
