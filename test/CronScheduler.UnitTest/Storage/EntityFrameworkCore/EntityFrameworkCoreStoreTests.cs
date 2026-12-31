using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Monitoring;
using CronScheduler.Extensions.Scheduler;
using CronScheduler.Extensions.Storage;
using CronScheduler.Storage.EntityFrameworkCore;
using CronScheduler.Storage.EntityFrameworkCore.Stores;
using CronScheduler.UnitTest.TestJobs;

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

using Xunit;

using static CronScheduler.UnitTest.TestJobs.SchedulerHarness;

namespace CronScheduler.UnitTest.Storage.EntityFrameworkCore;

public sealed class EntityFrameworkCoreStoreTests : IDisposable
{
    private const string Seeded = "0 1 * * *";
    private const string Edited = "0 7 * * *";
    private const string Table = "CronSchedulerJobs";

    private readonly string _directory = Directory.CreateTempSubdirectory("cron-store-").FullName;

    private string Connection => $"Data Source={Path.Combine(_directory, "store.db")};Pooling=False";

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public async Task EnsureCreated_Creates_The_Table()
    {
        await using var h = Store();

        Resolve(h).Get("x");

        Assert.True(TableExists(Table));
    }

    [Fact]
    public async Task Without_EnsureCreated_Nothing_Is_Created()
    {
        await using var h = Store(o => o.EnsureCreated = false);

        var row = Resolve(h).GetOrAdd(Seed("x"));

        Assert.Equal(Seeded, row.CronSchedule);
        Assert.False(TableExists(Table));
    }

    [Fact]
    public async Task An_Existing_Database_Without_The_Table_Gets_It()
    {
        Execute("CREATE TABLE Other (Id INTEGER)");
        await using var h = Store();

        Resolve(h).GetOrAdd(Seed("x"));

        Assert.Equal(1L, Scalar($"SELECT COUNT(*) FROM {Table}"));
    }

    [Fact]
    public async Task Creating_The_Table_In_A_Shared_Database_Logs_No_Error()
    {
        Execute("CREATE TABLE Other (Id INTEGER)");
        Assert.False(TableExists(Table));
        await using var h = Store();

        Resolve(h).GetOrAdd(Seed("x"));

        Assert.True(TableExists(Table));
        Assert.Equal(Seeded, Resolve(h).Get("x")!.CronSchedule);

        // the commands of EF Core reach the captured log.
        Assert.Contains(h.Logs.Entries, e => e.Message.Contains("CREATE TABLE"));
        Assert.DoesNotContain(h.Logs.Entries, e => e.Level >= LogLevel.Error);
    }

    [Fact]
    public async Task Seeding_Inserts_Once_And_A_Second_Instance_Returns_The_Stored_Row()
    {
        await using var first = Store();
        var seed = Seed("x");
        seed.CronJitterSeed = 5;
        seed.OverlapPolicy = OverlapPolicy.QueueOne;
        Resolve(first).GetOrAdd(seed);
        await using var second = Store();

        var row = Resolve(second).GetOrAdd(Seed("x", Edited));

        Assert.Equal((Seeded, "UTC", 5, OverlapPolicy.QueueOne, 1L), (row.CronSchedule, row.CronTimeZone, row.CronJitterSeed, row.OverlapPolicy, row.Version));
        Assert.Equal(1L, Scalar($"SELECT COUNT(*) FROM {Table}"));
        Assert.Equal("QueueOne", Scalar($"SELECT OverlapPolicy FROM {Table}"));
        Assert.NotSame(Resolve(second).Get("x"), Resolve(second).Get("x"));
    }

    [Fact]
    public async Task Known_Rows_Are_Read_From_The_Snapshot()
    {
        await using var h = Store();
        var store = Resolve(h);
        store.GetOrAdd(Seed("x"));
        Execute($"DROP TABLE {Table}");

        Assert.Equal(Seeded, store.Get("x")!.CronSchedule);
        Assert.Equal(Seeded, store.GetOrAdd(Seed("x", Edited)).CronSchedule);
    }

    [Fact]
    public async Task A_Seed_Conflict_Returns_The_Row_Of_The_Other_Instance()
    {
        await using var first = Store();
        Assert.Null(Resolve(first).Get("x"));
        await using var second = Store();
        Resolve(second).GetOrAdd(Seed("x", Edited));

        var row = Resolve(first).GetOrAdd(Seed("x"));

        Assert.Equal(Edited, row.CronSchedule);
        Assert.Equal(Edited, Resolve(first).Get("x")!.CronSchedule);
    }

    [Fact]
    public async Task A_Failed_Seed_Returns_The_Seed_And_Is_Not_Kept()
    {
        await using var h = Store();
        var store = Resolve(h);
        Assert.Null(store.Get("x"));
        Execute($"CREATE TRIGGER NoInsert BEFORE INSERT ON {Table} BEGIN SELECT RAISE(ABORT, 'no'); END");

        var row = store.GetOrAdd(Seed("x"));

        Assert.Equal(Seeded, row.CronSchedule);
        Assert.Null(store.Get("x"));
        Assert.Contains(h.Logs.Entries, e => e.Level == LogLevel.Error && e.Message.Contains("could not be added"));
    }

    [Fact]
    public async Task An_Empty_Schedule_Is_Not_Saved()
    {
        await using var h = Store();
        var store = Resolve(h);

        store.GetOrAdd(Seed("x", " "));

        Assert.Null(store.Get("x"));
        Assert.Equal(0L, Scalar($"SELECT COUNT(*) FROM {Table}"));
    }

    [Fact]
    public async Task Saved_Schedule_And_Pause_Are_Read_By_A_New_Instance()
    {
        await using var first = Store();
        var store = Resolve(first);
        var versions = new List<long> { store.GetOrAdd(Seed("x")).Version };

        var edit = Seed("x", Edited);
        edit.CronTimeZone = "Europe/Paris";
        versions.Add(store.SaveSchedule(edit).Version);
        var pause = Seed("x");
        pause.IsPaused = true;
        versions.Add(store.SavePaused(pause).Version);

        await using var second = Store();
        var row = Resolve(second).Get("x")!;

        Assert.Equal(new long[] { 1, 2, 3 }, versions);
        Assert.Equal((Edited, "Europe/Paris", true, 3L), (row.CronSchedule, row.CronTimeZone, row.IsPaused, row.Version));
        Assert.Equal(3L, store.Get("x")!.Version);
    }

    [Fact]
    public async Task A_Save_Without_A_Row_Inserts_It_Whole()
    {
        await using var h = Store();
        var options = Seed("x", Edited);
        options.IsPaused = true;
        options.RunImmediately = true;

        var row = Resolve(h).SavePaused(options);

        Assert.Equal((Edited, true, true, 1L), (row.CronSchedule, row.IsPaused, row.RunImmediately, row.Version));
        Assert.Equal(1L, Resolve(h).Get("x")!.Version);
    }

    [Fact]
    public async Task Field_Level_Writes_Keep_The_Other_Instances_Change()
    {
        await using var a = Store();
        await using var b = Store();
        Resolve(a).GetOrAdd(Seed("x"));
        Resolve(b).Get("x");

        Resolve(b).SaveSchedule(Seed("x", Edited));
        var stale = Seed("x");
        stale.IsPaused = true;
        var row = Resolve(a).SavePaused(stale);

        Assert.Equal((Edited, true, 3L), (row.CronSchedule, row.IsPaused, row.Version));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Two_Instances_Apply_The_Columns_The_Other_Wrote(bool pauseFirst)
    {
        var job = new ProbeJob("X");
        await using var a = Host(job);
        await using var b = Host(new ProbeJob("X"));
        await a.StartAsync();
        await b.StartAsync();

        if (pauseFirst)
        {
            Assert.True(a.Control.Pause("X"));
            Assert.True(Editor(b).UpdateSchedule("X", Edited, "UTC").Succeeded);
        }
        else
        {
            Assert.True(Editor(a).UpdateSchedule("X", Edited, "UTC").Succeeded);
            Assert.True(b.Control.Pause("X"));
        }

        Assert.True(b.Control.IsPaused("X"));
        Assert.Equal(Edited, b.Services.GetRequiredService<ISchedulerMonitor>().GetJob("X")!.CronSchedule);
        Assert.Equal(Edited, Scalar($"SELECT CronSchedule FROM {Table}"));
        Assert.Equal(1L, Scalar($"SELECT IsPaused FROM {Table}"));
    }

    [Fact]
    public async Task A_Stale_Poll_Does_Not_Put_The_Older_Row_Back()
    {
        await using var h = Store();
        var store = Resolve(h);
        store.GetOrAdd(Seed("x"));
        var fired = 0;
        using var registration = ChangeToken.OnChange(store.GetChangeToken, () => fired++);
        store.AfterPollRead = () =>
        {
            store.SaveSchedule(Seed("x", Edited));

            return Task.CompletedTask;
        };

        await store.PollAsync(TestContext.Current.CancellationToken);

        Assert.Equal(Edited, store.Get("x")!.CronSchedule);
        Assert.Equal(0, fired);
    }

    [Fact]
    public async Task A_Stale_Poll_Does_Not_Remove_A_Row_Added_After_Its_Read()
    {
        await using var h = Store();
        var store = Resolve(h);
        store.Get("x");
        store.AfterPollRead = () =>
        {
            store.GetOrAdd(Seed("x"));

            return Task.CompletedTask;
        };

        await store.PollAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(store.Get("x"));
    }

    [Fact]
    public async Task The_Timer_Poll_Picks_Up_Newer_Rows_And_Fires_Once()
    {
        await using var h = Store();
        var store = Resolve(h);
        store.GetOrAdd(Seed("x"));
        var fired = 0;
        using var registration = ChangeToken.OnChange(store.GetChangeToken, () => Interlocked.Increment(ref fired));
        var interval = store.Options.PollInterval;
        using var poller = h.Services.GetServices<IHostedService>().OfType<CronSchedulerStorePoller>().Single();
        await poller.StartAsync(TestContext.Current.CancellationToken);

        // each poll is over once the delay after it is created.
        async Task PollAsync(int number)
        {
            await UntilAsync(() => h.Time.DueTimes.Count(d => d == interval) >= number, "the poller to sleep");
            h.Time.Advance(interval);
            await UntilAsync(() => h.Time.DueTimes.Count(d => d == interval) > number, "the poll to end");
        }

        await PollAsync(1);
        Assert.Equal(0, fired);

        Execute($"UPDATE {Table} SET CronSchedule = '{Edited}', Version = Version + 1");
        await PollAsync(2);
        Assert.Equal((Edited, 1), (store.Get("x")!.CronSchedule, fired));

        Execute($"UPDATE {Table} SET CronSchedule = '{Seeded}'");
        await PollAsync(3);
        Assert.Equal((Edited, 1), (store.Get("x")!.CronSchedule, fired));

        Execute($"DELETE FROM {Table}");
        await PollAsync(4);
        Assert.Null(store.Get("x"));
        Assert.Equal(2, fired);

        await poller.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_Failed_Poll_Warns_And_Keeps_The_Snapshot()
    {
        await using var h = Store();
        var store = Resolve(h);
        store.GetOrAdd(Seed("x"));
        Execute($"DROP TABLE {Table}");

        await store.PollAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(store.Get("x"));
        Assert.Contains(h.Logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("could not be polled"));
    }

    [Fact]
    public async Task An_Unreadable_Database_Serves_Seeds_Until_A_Poll_Reads_It()
    {
        var directory = Path.Combine(_directory, "missing");
        var connection = $"Data Source={Path.Combine(directory, "store.db")};Pooling=False";
        await using var h = Store(connection: connection);
        var store = Resolve(h);
        var fired = 0;
        using var registration = ChangeToken.OnChange(store.GetChangeToken, () => fired++);

        Assert.Equal(Seeded, store.GetOrAdd(Seed("x")).CronSchedule);
        Assert.Null(store.Get("x"));
        Assert.Single(h.Logs.Entries, e => e.Level == LogLevel.Error && e.Message.Contains("could not be read"));

        Directory.CreateDirectory(directory);
        await store.PollAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, fired);
        store.GetOrAdd(Seed("x"));
        Assert.NotNull(store.Get("x"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_Failed_Save_Throws_And_Keeps_The_Snapshot(bool schedule)
    {
        await using var h = Store();
        var store = Resolve(h);
        store.GetOrAdd(Seed("x"));
        Execute($"DROP TABLE {Table}");
        var options = Seed("x", Edited);
        options.IsPaused = true;

        Assert.ThrowsAny<Exception>(() => schedule ? store.SaveSchedule(options) : store.SavePaused(options));

        var row = store.Get("x")!;
        Assert.Equal((Seeded, false, 1L), (row.CronSchedule, row.IsPaused, row.Version));
    }

    [Theory]
    [InlineData(500, "CronSchedulerJobs")]
    [InlineData(30000, "")]
    [InlineData(30000, " ")]
    public async Task Invalid_Options_Fail(int pollMilliseconds, string table)
    {
        await using var h = Store(o =>
        {
            o.PollInterval = TimeSpan.FromMilliseconds(pollMilliseconds);
            o.TableName = table;
        });

        Assert.Throws<OptionsValidationException>(() => h.Services.GetRequiredService<ISchedulerOptionsStore>());
    }

    [Fact]
    public async Task An_Infinite_Interval_Does_Not_Poll()
    {
        await using var h = Store(o => o.PollInterval = Timeout.InfiniteTimeSpan);
        using var poller = h.Services.GetServices<IHostedService>().OfType<CronSchedulerStorePoller>().Single();

        await poller.StartAsync(TestContext.Current.CancellationToken);
        await poller.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(8), TestContext.Current.CancellationToken);

        Assert.Empty(h.Time.DueTimes);
    }

    [Fact]
    public void A_Null_DbContext_Callback_Throws()
    {
        var builder = new SchedulerBuilder(new ServiceCollection());

        Assert.Throws<ArgumentNullException>(() => builder.UseEntityFrameworkCoreStore((Action<DbContextOptionsBuilder>)null!));
    }

    [Fact]
    public async Task An_Application_Context_Is_Used_And_Never_Created()
    {
        await using var h = SchedulerHarness.Create(s =>
        {
            s.AddDbContext<AppDbContext>(o => o.UseSqlite(Connection));
            s.AddScheduler(b => b.UseEntityFrameworkCoreStore<AppDbContext>());
        });
        var store = h.Services.GetRequiredService<ISchedulerOptionsStore>();

        Assert.Equal(Seeded, store.GetOrAdd(Seed("x")).CronSchedule);
        Assert.False(TableExists("Jobs"));

        using (var scope = h.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureCreated();
        }

        store.SaveSchedule(Seed("x", Edited));

        Assert.Equal(Edited, Scalar("SELECT CronSchedule FROM Jobs"));
        Assert.Equal(Edited, store.Get("x")!.CronSchedule);
        Assert.False(TableExists(Table));
    }

    [Fact]
    public async Task The_Configured_Table_Name_Is_Used_Per_Store()
    {
        await using var first = Store();
        await using var second = Store(o => o.TableName = "Renamed");

        Resolve(first).GetOrAdd(Seed("x"));
        Resolve(second).GetOrAdd(Seed("y"));

        Assert.Equal("y", Scalar("SELECT JobName FROM Renamed"));
    }

    [Fact]
    public async Task A_Host_Runs_The_Job_On_The_Stored_Schedule()
    {
        await using (var seeding = Store())
        {
            Resolve(seeding).GetOrAdd(Seed("run", EveryMinute));
        }

        var job = new ProbeJob("run");
        await using var h = Host(job);
        await h.StartAsync();

        await h.AdvanceUntilAsync(() => job.Runs > 0, "the job to run");
    }

    [Fact]
    public async Task A_Save_That_Loses_The_Insert_Race_Updates_The_Row()
    {
        await using var h = Store();
        var store = Resolve(h);
        Assert.Null(store.Get("x"));

        // the trigger plays the other instance: its row is kept and the insert of this one fails.
        Execute($"CREATE TRIGGER Race BEFORE INSERT ON {Table} BEGIN INSERT INTO {Table} VALUES (NEW.JobName, '{Seeded}', 'UTC', NULL, 0, 'Skip', 1, 0, 1, NEW.UpdatedAtUtc); SELECT RAISE(FAIL, 'conflict'); END");

        var row = store.SaveSchedule(Seed("x", Edited));

        Assert.Equal((Edited, 2L), (row.CronSchedule, row.Version));
    }

    [Fact]
    public async Task The_Token_Is_Replaced_When_It_Fires()
    {
        await using var h = Store();
        var store = Resolve(h);
        store.GetOrAdd(Seed("x"));
        var before = store.GetChangeToken();
        Execute($"UPDATE {Table} SET Version = Version + 1");

        await store.PollAsync(TestContext.Current.CancellationToken);

        Assert.True(before.HasChanged);
        Assert.False(store.GetChangeToken().HasChanged);
    }

    [Fact]
    public void The_Model_Maps_The_Table_The_Schema_And_The_Version_Token()
    {
        var options = new DbContextOptionsBuilder<CronSchedulerStoreDbContext>().UseSqlite(Connection).Options;
        using var context = new CronSchedulerStoreDbContext(options, "Jobs", "cron");

        var entity = context.Model.FindEntityType(typeof(CronSchedulerJobEntity))!;

        Assert.Equal(("Jobs", "cron"), (entity.GetTableName(), entity.GetSchema()));
        Assert.True(entity.FindProperty(nameof(CronSchedulerJobEntity.Version))!.IsConcurrencyToken);
    }

    [Fact]
    public async Task Every_Write_Stamps_The_Time_Of_The_Provider()
    {
        await using var h = Store();
        var store = Resolve(h);
        DateTime Stamp() => DateTime.Parse((string)Scalar($"SELECT UpdatedAtUtc FROM {Table}")!, System.Globalization.CultureInfo.InvariantCulture);

        store.GetOrAdd(Seed("x"));
        Assert.Equal(h.Time.GetUtcNow().UtcDateTime, Stamp());

        h.Time.Advance(TimeSpan.FromHours(1));
        store.SaveSchedule(Seed("x", Edited));
        Assert.Equal(h.Time.GetUtcNow().UtcDateTime, Stamp());

        h.Time.Advance(TimeSpan.FromHours(1));
        store.SavePaused(Seed("x"));
        Assert.Equal(h.Time.GetUtcNow().UtcDateTime, Stamp());
    }

    private static StoredJobOptions Seed(string name, string cron = Seeded)
    {
        return new StoredJobOptions { JobName = name, CronSchedule = cron, CronTimeZone = "UTC" };
    }

    private static EntityFrameworkCoreSchedulerOptionsStore Resolve(SchedulerHarness h)
    {
        return Assert.IsType<EntityFrameworkCoreSchedulerOptionsStore>(h.Services.GetRequiredService<ISchedulerOptionsStore>());
    }

    private static IScheduleEditor Editor(SchedulerHarness h)
    {
        return h.Services.GetRequiredService<IScheduleEditor>();
    }

    private SchedulerHarness Store(Action<CronSchedulerStoreOptions>? configure = null, string? connection = null)
    {
        return SchedulerHarness.Create(s =>
            s.AddScheduler(b => b.UseEntityFrameworkCoreStore(db => db.UseSqlite(connection ?? Connection), configure)));
    }

    // the configured schedule never occurs.
    private SchedulerHarness Host(ProbeJob job)
    {
        return SchedulerHarness.Create(
            s => s.AddScheduler(b =>
            {
                b.AddJob(_ => job, jobName: job.Name);
                b.UseEntityFrameworkCoreStore(db => db.UseSqlite(Connection), o => o.PollInterval = Timeout.InfiniteTimeSpan);
            }),
            new Dictionary<string, string?>
            {
                [$"SchedulerJobs:{job.Name}:CronSchedule"] = "0 0 1 1 *",
                [$"SchedulerJobs:{job.Name}:CronTimeZone"] = "UTC"
            });
    }

    private bool TableExists(string name)
    {
        return (long)Scalar($"SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = '{name}'")! == 1;
    }

    private void Execute(string sql)
    {
        using var connection = new SqliteConnection(Connection);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private object? Scalar(string sql)
    {
        using var connection = new SqliteConnection(Connection);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;

        return command.ExecuteScalar();
    }

    private sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.ApplyCronSchedulerStore("Jobs", null);
        }
    }
}
