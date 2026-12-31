using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Internal;
using CronScheduler.Extensions.Monitoring;
using CronScheduler.Extensions.Scheduler;
using CronScheduler.Extensions.Storage;
using CronScheduler.UnitTest.TestJobs;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

using Xunit;

using static CronScheduler.UnitTest.TestJobs.SchedulerHarness;

namespace CronScheduler.UnitTest.Storage;

public class OptionsStoreTests
{
    private const string Configured = "0 1 * * *";
    private const string Stored = "0 2 * * *";
    private const string Edited = "0 7 * * *";
    private const string Other = "0 9 * * *";
    private const string Never = "0 0 30 2 *";
    private const string MissingRow = "is missing from the options store; keeping the last options. It is reseeded at the next startup.";

    [Fact]
    public async Task Default_Store_Keeps_The_Edit_Until_A_Reload_Takes_The_Configured_Schedule()
    {
        var job = new ProbeJob();
        await using var h = Host(null, job);
        await h.StartAsync();

        Assert.True(Editor(h).UpdateSchedule(job.Name, Edited, null).Succeeded);
        Assert.Equal(Edited, h.Services.GetRequiredService<ISchedulerOptionsStore>().Get(job.Name)!.CronSchedule);
        Assert.Equal(Edited, Schedule(h, job));

        h.Configuration[$"SchedulerJobs:{job.Name}:CronSchedule"] = Other;
        h.Configuration.Reload();

        Assert.Equal(Other, Schedule(h, job));
    }

    [Fact]
    public async Task A_Stored_Row_Wins_Over_Configuration()
    {
        var job = new ProbeJob();
        var store = new FakeStore(Row(job, Stored));
        await using var h = Host(store, job);
        await h.StartAsync();

        Assert.Equal(Stored, Schedule(h, job));
        Assert.Equal(0, store.GetOrAddCalls);
    }

    [Fact]
    public async Task A_Job_Without_A_Row_Is_Seeded_Once_With_The_Configured_Values()
    {
        var job = new ProbeJob();
        var store = new FakeStore();
        await using var h = Host(store, job);
        await h.StartAsync();

        h.Configuration.Reload();

        Assert.Equal(1, store.GetOrAddCalls);
        Assert.Equal(Configured, store.Rows[job.Name].CronSchedule);
        Assert.Equal("UTC", store.Rows[job.Name].CronTimeZone);
        Assert.Equal(1, store.Rows[job.Name].Version);
    }

    [Fact]
    public async Task An_Edit_Without_A_Zone_Saves_The_Current_Zone_And_Leaves_The_Paused_Flag()
    {
        var job = new ProbeJob();
        var row = Row(job, Stored);
        row.CronTimeZone = "Asia/Kathmandu";
        row.IsPaused = true;
        var store = new FakeStore(row);
        await using var h = Host(store, job);
        await h.StartAsync();

        Assert.True(Editor(h).UpdateSchedule(job.Name, Edited, null).Succeeded);

        var saved = Assert.Single(store.ScheduleSaves);
        Assert.Equal(Edited, saved.CronSchedule);
        Assert.Equal("Asia/Kathmandu", saved.CronTimeZone);
        Assert.True(store.Rows[job.Name].IsPaused);
        Assert.Equal(Edited, store.Rows[job.Name].CronSchedule);
    }

    [Fact]
    public async Task A_Failed_Schedule_Save_Publishes_Nothing()
    {
        var job = new ProbeJob();
        var store = new FakeStore(Row(job, Stored)) { ThrowOnSaveSchedule = true };
        await using var h = Host(store, job);
        await h.StartAsync();
        var changes = 0;
        Editor(h).ScheduleChanged += (_, _) => changes++;
        var next = h.Registration.Jobs[job.Name].NextRunTime;

        var result = Editor(h).UpdateSchedule(job.Name, Edited, null);

        Assert.False(result.Succeeded);
        Assert.Equal("The schedule could not be saved to the options store. See the application log.", result.Error);
        Assert.Equal(Stored, Schedule(h, job));
        Assert.Equal(next, h.Registration.Jobs[job.Name].NextRunTime);
        Assert.Equal(0, changes);
        Assert.Contains(h.Logs.Entries, e => e.Level == LogLevel.Error && e.Exception?.Message == FakeStore.Failure);
    }

    [Fact]
    public async Task A_Failed_Pause_Save_Wins_Over_Stored_Changes_And_Is_Retried()
    {
        var job = new ProbeJob();
        var store = new FakeStore(Row(job, Stored)) { ThrowOnSavePaused = true };
        await using var h = Host(store, job);
        await h.StartAsync();

        Assert.True(h.Control.Pause(job.Name));
        Assert.True(h.Control.IsPaused(job.Name));
        Assert.Contains(h.Logs.Entries, e => e.Level == LogLevel.Error && e.Exception?.Message == FakeStore.Failure);

        store.Change(job.Name, r => r.CronSchedule = Other);

        Assert.True(h.Control.IsPaused(job.Name));
        Assert.Equal(Other, Schedule(h, job));
        Assert.Equal(2, store.SavePausedCalls);

        store.ThrowOnSavePaused = false;
        var failedAt = h.Time.GetUtcNow();
        await h.AdvanceUntilAsync(() => store.Rows[job.Name].IsPaused, "the retried save");

        Assert.InRange(h.Time.GetUtcNow() - failedAt, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(45));
        Assert.Equal(3, store.SavePausedCalls);

        // the override is cleared, so a later stored resume applies.
        store.Change(job.Name, r => r.IsPaused = false);
        Assert.False(h.Control.IsPaused(job.Name));
    }

    [Fact]
    public async Task A_Schedule_Save_Applies_The_Other_Columns_Of_The_Returned_Row()
    {
        var job = new ProbeJob();
        var store = new FakeStore(Row(job, Stored));
        await using var h = Host(store, job);
        await h.StartAsync();

        // another instance paused the job; this one has not polled it.
        store.Rows[job.Name].IsPaused = true;
        Assert.True(Editor(h).UpdateSchedule(job.Name, Edited, null).Succeeded);

        Assert.True(h.Control.IsPaused(job.Name));
        Assert.Equal(0, store.SavePausedCalls);
        Assert.True(store.Rows[job.Name].IsPaused);
        Assert.Equal(2, store.Rows[job.Name].Version);
    }

    [Fact]
    public async Task A_Pause_Save_Applies_The_Schedule_Of_The_Returned_Row()
    {
        var job = new ProbeJob();
        var store = new FakeStore(Row(job, Stored));
        await using var h = Host(store, job);
        await h.StartAsync();

        store.Rows[job.Name].CronSchedule = Other;
        Assert.True(h.Control.Pause(job.Name));

        Assert.Equal(Other, Schedule(h, job));
        Assert.True(h.Control.IsPaused(job.Name));
    }

    [Fact]
    public async Task A_Returned_Version_That_Skips_Ahead_Reloads_The_Job_From_The_Store()
    {
        var job = new ProbeJob();
        var store = new FakeStore(Row(job, Stored));
        await using var h = Host(store, job);
        await h.StartAsync();

        // the returned columns equal the applied ones; only the version tells that the row moved on.
        store.Rows[job.Name].Version += 2;
        store.PausedResult = returned =>
        {
            store.Rows[job.Name].CronSchedule = Other;
            return returned;
        };
        store.PausedResult = returned =>
        {
            var row = store.Rows[job.Name];
            row.CronSchedule = Other;
            row.IsPaused = false;
            row.Version++;
            return returned;
        };
        Assert.True(h.Control.Pause(job.Name));

        // reloaded and, with the newer stored flag, resumed.
        Assert.Equal(Other, Schedule(h, job));
        Assert.False(h.Control.IsPaused(job.Name));
    }

    [Fact]
    public async Task A_Resume_During_A_Pause_Save_Is_Saved_Afterwards()
    {
        var job = new ProbeJob();
        var store = new FakeStore(Row(job, Stored));
        await using var h = Host(store, job);
        await h.StartAsync();
        store.PausedResult = returned =>
        {
            store.PausedResult = null;
            Assert.True(h.Control.Resume(job.Name));
            return returned;
        };

        Assert.True(h.Control.Pause(job.Name));

        Assert.False(h.Control.IsPaused(job.Name));
        Assert.False(store.Rows[job.Name].IsPaused);
        Assert.Equal(2, store.SavePausedCalls);
    }

    [Fact]
    public async Task A_Pause_Completing_Before_An_Edit_Is_Merged_Stays()
    {
        var job = new ProbeJob();
        var store = new FakeStore(Row(job, Stored));
        await using var h = Host(store, job);
        await h.StartAsync();
        var editor = (ScheduleEditor)Editor(h);
        editor.Merging = () => Assert.True(h.Control.Pause(job.Name));

        Assert.True(editor.UpdateSchedule(job.Name, Edited, null).Succeeded);

        Assert.True(h.Control.IsPaused(job.Name));
        Assert.True(store.Rows[job.Name].IsPaused);
    }

    [Fact]
    public async Task An_Edit_Does_Not_Resume_A_Job_Whose_Pause_Is_Not_Saved()
    {
        var job = new ProbeJob();
        var store = new FakeStore(Row(job, Stored)) { ThrowOnSavePaused = true };
        await using var h = Host(store, job);
        await h.StartAsync();
        Assert.True(h.Control.Pause(job.Name));

        Assert.True(Editor(h).UpdateSchedule(job.Name, Edited, null).Succeeded);

        Assert.True(h.Control.IsPaused(job.Name));
    }

    [Fact]
    public async Task An_Older_Edit_Merged_Late_Leaves_The_Newer_Schedule_As_The_Last_Valid_One()
    {
        var job = new ProbeJob();
        var store = new FakeStore(Row(job, Stored));
        await using var h = Host(store, job);
        await h.StartAsync();
        var editor = (ScheduleEditor)Editor(h);

        // the second edit runs completely between the publish and the merge of the first one.
        editor.Merging = () =>
        {
            editor.Merging = null;
            Assert.True(editor.UpdateSchedule(job.Name, Other, null).Succeeded);
        };
        Assert.True(editor.UpdateSchedule(job.Name, Edited, null).Succeeded);

        store.Rows.Remove(job.Name);
        store.Fire();

        Assert.Equal(Other, Schedule(h, job));
    }

    [Fact]
    public async Task An_Edit_Of_A_Row_Seeded_Again_With_A_Lower_Version_Is_The_Last_Valid_One()
    {
        var job = new ProbeJob();
        var row = Row(job, Stored);
        row.Version = 5;
        var store = new FakeStore(row);
        await using var h = Host(store, job);
        await h.StartAsync();

        store.Rows[job.Name].Version = 1;
        Assert.True(Editor(h).UpdateSchedule(job.Name, Edited, null).Succeeded);
        store.Rows.Remove(job.Name);
        store.Fire();

        Assert.Equal(Edited, Schedule(h, job));
    }

    [Fact]
    public async Task A_Paused_Row_With_Version_Zero_Is_Applied()
    {
        var job = new ProbeJob();
        var row = Row(job, Stored);
        row.Version = 0;
        row.IsPaused = true;
        var store = new FakeStore(row);
        await using var h = Host(store, job);
        await h.StartAsync();

        Assert.True(h.Control.IsPaused(job.Name));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(2, true)]
    public async Task A_Deleted_Row_Is_Not_Recreated_While_The_Host_Runs(int changes, bool pausedCheckFirst)
    {
        var job = new ProbeJob();
        var store = new FakeStore();

        await using (var h = Host(store, job))
        {
            await h.StartAsync();

            if (pausedCheckFirst)
            {
                store.ReverseSubscribers();
            }

            for (var i = 0; i < changes; i++)
            {
                store.Change(job.Name, r =>
                {
                    r.CronSchedule = i == changes - 1 ? Stored : Other;
                    r.IsPaused = i == changes - 1;
                });
            }

            Assert.Equal(Stored, Schedule(h, job));
            Assert.True(h.Control.IsPaused(job.Name));

            store.Rows.Remove(job.Name);
            store.Fire();

            Assert.Contains(h.Logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains(MissingRow));
            Assert.Equal(Stored, Schedule(h, job));
            Assert.True(h.Control.IsPaused(job.Name));
            Assert.Equal(1, store.GetOrAddCalls);
            Assert.Empty(store.ScheduleSaves);
            Assert.Equal(0, store.SavePausedCalls);
            Assert.Empty(store.Rows);
        }

        await using var restarted = Host(store, job);
        await restarted.StartAsync();

        Assert.Equal(1, store.Rows[job.Name].Version);
    }

    [Fact]
    public async Task Default_Store_Leaves_An_Explicitly_Set_Schedule_When_Paused()
    {
        var job = new ProbeJob();
        await using var h = Host(null, job);
        await h.StartAsync();

        Assert.True(h.Control.Pause(job.Name));
        Assert.True(h.Control.Resume(job.Name));
        Assert.True(h.Registration.AddOrUpdate(job.Name, job, new SchedulerOptions { CronSchedule = Edited }));
        Assert.True(h.Control.Pause(job.Name));

        Assert.Equal(Edited, Schedule(h, job));
        Assert.True(h.Control.IsPaused(job.Name));
    }

    [Fact]
    public async Task A_Pause_Does_Not_Merge_Into_An_Explicitly_Set_Job()
    {
        var job = new ProbeJob();
        var store = new FakeStore(Row(job, Stored));
        await using var h = Host(store, job);
        await h.StartAsync();

        Assert.True(h.Registration.AddOrUpdate(job.Name, job, new SchedulerOptions { CronSchedule = Edited }));
        store.PausedResult = returned =>
        {
            returned.CronSchedule = Other;
            return returned;
        };
        Assert.True(h.Control.Pause(job.Name));

        Assert.Equal(Edited, Schedule(h, job));
        Assert.True(h.Control.IsPaused(job.Name));
    }

    [Fact]
    public async Task Pause_And_Edit_Write_Their_Own_Columns_Only()
    {
        var edited = new ProbeJob();
        var paused = new ProbeJob();
        var store = new FakeStore(Row(edited, Stored), Row(paused, Stored));
        await using var h = SchedulerHarness.Create(
            s => s.AddScheduler(b =>
            {
                b.UseOptionsStore(_ => store);
                b.AddJob(_ => edited, jobName: edited.Name);
                b.AddJob(_ => paused, jobName: paused.Name);
            }),
            Settings(edited, Configured).Concat(Settings(paused, Configured)).ToDictionary(x => x.Key, x => x.Value));
        await h.StartAsync();

        // another instance changed each row in the other column.
        store.Rows[edited.Name].IsPaused = true;
        store.Rows[paused.Name].CronSchedule = Other;
        Assert.True(Editor(h).UpdateSchedule(edited.Name, Edited, null).Succeeded);
        Assert.True(h.Control.Pause(paused.Name));

        Assert.Equal((Edited, true), (store.Rows[edited.Name].CronSchedule, store.Rows[edited.Name].IsPaused));
        Assert.Equal((Other, true), (store.Rows[paused.Name].CronSchedule, store.Rows[paused.Name].IsPaused));
    }

    [Fact]
    public async Task A_Row_With_A_Lower_Version_Changes_Nothing()
    {
        var job = new ProbeJob();
        var row = Row(job, Stored);
        row.Version = 5;
        var store = new FakeStore(row);
        await using var h = Host(store, job);
        await h.StartAsync();

        store.Rows[job.Name].CronSchedule = Other;
        store.Rows[job.Name].IsPaused = true;
        store.Rows[job.Name].Version = 3;
        store.Fire();

        Assert.Equal(Stored, Schedule(h, job));
        Assert.False(h.Control.IsPaused(job.Name));
    }

    [Fact]
    public async Task A_Stored_Paused_Job_Does_Not_Run_Immediately_At_Start()
    {
        var job = new ProbeJob();
        var row = Row(job, EveryMinute);
        row.IsPaused = true;
        row.RunImmediately = true;
        var store = new FakeStore(row);
        await using var h = Host(store, job);
        await h.StartAsync();
        h.Time.Advance(TimeSpan.FromMinutes(1));
        await SettleAsync();

        Assert.True(h.Control.IsPaused(job.Name));
        Assert.Equal(0, job.Runs);
        Assert.Equal(0, store.SavePausedCalls);
    }

    [Fact]
    public async Task A_Newer_Row_Applies_The_Schedule_And_The_Paused_Flag()
    {
        var job = new ProbeJob();
        var store = new FakeStore(Row(job, Stored));
        await using var h = Host(store, job);
        await h.StartAsync();

        store.Change(job.Name, r =>
        {
            r.CronSchedule = Other;
            r.IsPaused = true;
        });

        Assert.Equal(Other, Schedule(h, job));
        Assert.True(h.Control.IsPaused(job.Name));

        store.Change(job.Name, r => r.IsPaused = false);

        Assert.False(h.Control.IsPaused(job.Name));
        Assert.Equal(0, store.SavePausedCalls);
    }

    [Theory]
    [InlineData("not a cron", "UTC")]
    [InlineData(Configured, "Nowhere/Unknown")]
    [InlineData(Never, "UTC")]
    public async Task An_Invalid_Seed_Is_Never_Written(string cron, string zone)
    {
        var job = new ProbeJob();
        var store = new FakeStore();
        await using var h = Host(store, job, cron, zone);

        await Assert.ThrowsAsync<OptionsValidationException>(() => h.StartAsync());

        Assert.Equal(0, store.GetOrAddCalls);
        Assert.Empty(store.Rows);
    }

    [Theory]
    [InlineData("not a cron", "UTC")]
    [InlineData(Configured, "Nowhere/Unknown")]
    public async Task A_Valid_Row_Replaces_An_Invalid_Seed(string cron, string zone)
    {
        var job = new ProbeJob();
        var store = new FakeStore(Row(job, Stored));
        await using var h = Host(store, job, cron, zone);
        await h.StartAsync();

        Assert.Equal(Stored, Schedule(h, job));
        Assert.Equal(0, store.GetOrAddCalls);
    }

    [Theory]
    [InlineData("not a cron", "UTC")]
    [InlineData(Stored, "Nowhere/Unknown")]
    [InlineData(Never, "UTC")]
    public async Task An_Invalid_Stored_Row_At_Start_Leaves_The_Configured_Schedule(string cron, string zone)
    {
        var job = new ProbeJob();
        var row = Row(job, cron);
        row.CronTimeZone = zone;
        var store = new FakeStore(row);
        await using var h = Host(store, job);
        await h.StartAsync();

        Assert.Equal(Configured, Schedule(h, job));
        Assert.Contains(h.Logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("is invalid"));
        Assert.Equal((cron, zone, 1L), (store.Rows[job.Name].CronSchedule, store.Rows[job.Name].CronTimeZone, store.Rows[job.Name].Version));
        Assert.Equal(0, store.GetOrAddCalls);
    }

    [Theory]
    [InlineData("not a cron", "UTC")]
    [InlineData(Other, "Nowhere/Unknown")]
    [InlineData(Never, "UTC")]
    public async Task An_Invalid_Changed_Row_Keeps_The_Last_Valid_Schedule(string cron, string zone)
    {
        var job = new ProbeJob();
        var store = new FakeStore(Row(job, Stored));
        await using var h = Host(store, job);
        await h.StartAsync();

        store.Change(job.Name, r =>
        {
            r.CronSchedule = cron;
            r.CronTimeZone = zone;
        });

        Assert.Equal(Stored, Schedule(h, job));
        Assert.Contains(h.Logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("is invalid"));
        Assert.Equal((cron, zone, 2L), (store.Rows[job.Name].CronSchedule, store.Rows[job.Name].CronTimeZone, store.Rows[job.Name].Version));
    }

    [Fact]
    public async Task A_Polled_Reload_Does_Not_Overwrite_An_Edit_Made_After_Its_Read()
    {
        var job = new ProbeJob();
        var store = new FakeStore(Row(job, Stored));
        var seam = new Seam(job.Name);
        await using var h = Host(store, job, seam: seam);
        await h.StartAsync();

        var passes = 0;
        seam.Applied = () =>
        {
            if (++passes == 1)
            {
                Assert.True(Editor(h).UpdateSchedule(job.Name, Edited, null).Succeeded);
            }
        };
        store.Change(job.Name, r => r.CronSchedule = Other);

        Assert.Equal(Edited, store.Rows[job.Name].CronSchedule);
        Assert.Equal(Edited, Schedule(h, job));
        Assert.Equal(2, passes);
    }

    [Fact]
    public async Task A_Reload_Superseded_On_Every_Read_Keeps_The_Published_Schedule()
    {
        var job = new ProbeJob();
        var store = new FakeStore(Row(job, Stored));
        var seam = new Seam(job.Name);
        await using var h = Host(store, job, seam: seam);
        await h.StartAsync();

        var passes = 0;
        seam.Applied = () =>
        {
            passes++;
            Assert.True(Editor(h).UpdateSchedule(job.Name, Edited, null).Succeeded);
        };
        store.Change(job.Name, r => r.CronSchedule = Other);

        // the first read and three re-reads.
        Assert.Equal(4, passes);
        Assert.Single(h.Logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("changed during every read"));
        Assert.Equal(Edited, Schedule(h, job));
    }

    [Fact]
    public async Task A_Row_Polled_During_A_Save_Stays_The_Last_Valid_One()
    {
        var job = new ProbeJob();
        var store = new FakeStore(Row(job, Stored));
        var seam = new Seam(job.Name);
        await using var h = Host(store, job, seam: seam);
        await h.StartAsync();

        var applied = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var passes = 0;
        seam.Applied = () =>
        {
            if (++passes == 1)
            {
                store.Rows.Remove(job.Name);
                applied.SetResult();
            }
        };
        Task? poll = null;
        store.ScheduleSaved = () =>
        {
            // blocks at the publish gate, which the edit holds, after it applied the newer row.
            poll = Task.Factory.StartNew(
                () => store.Change(job.Name, r => r.CronSchedule = Other),
                TaskCreationOptions.LongRunning);
            Assert.True(applied.Task.Wait(TimeSpan.FromSeconds(30)), "the polled row was not applied");
        };

        Assert.True(Editor(h).UpdateSchedule(job.Name, Edited, null).Succeeded);
        await poll!;

        Assert.Equal(Other, Schedule(h, job));
    }

    [Fact]
    public async Task Concurrent_Pauses_Edits_And_Polls_Leave_The_Job_As_Stored()
    {
        var job = new ProbeJob();
        var store = new ConcurrentStore(Row(job, Stored));
        await using var h = Host(store, job);
        await h.StartAsync();
        var editor = Editor(h);

        for (var i = 0; i < 500; i++)
        {
            using var start = new Barrier(5);

            Task Run(Action action) => Task.Factory.StartNew(
                () =>
                {
                    start.SignalAndWait();
                    action();
                },
                TaskCreationOptions.LongRunning);

            await Task.WhenAll(
                Run(() => h.Control.Pause(job.Name)),
                Run(() => h.Control.Resume(job.Name)),
                Run(() => Assert.True(editor.UpdateSchedule(job.Name, Edited, null).Succeeded)),
                Run(() => Assert.True(editor.UpdateSchedule(job.Name, Configured, null).Succeeded)),
                Run(() => store.ChangeSchedule(job.Name, Other)));

            var row = store.Get(job.Name)!;

            Assert.Equal((i, row.CronSchedule, row.IsPaused), (i, Schedule(h, job), h.Control.IsPaused(job.Name)));
        }
    }

    [Fact]
    public async Task A_Reload_In_Flight_Does_Not_Overwrite_A_Newer_Reload()
    {
        var job = new ProbeJob();
        var store = new FakeStore(Row(job, Stored));
        var seam = new Seam(job.Name);
        await using var h = Host(store, job, seam: seam);
        await h.StartAsync();

        var passes = 0;
        seam.Applied = () =>
        {
            if (++passes == 1)
            {
                // another instance wrote twice; the pause returns that row and reloads first.
                store.Rows[job.Name].CronSchedule = Edited;
                store.Rows[job.Name].Version += 2;
                h.Control.Pause(job.Name);
            }
        };
        store.Change(job.Name, r => r.CronSchedule = Other);

        Assert.Equal(Edited, store.Rows[job.Name].CronSchedule);
        Assert.Equal(Edited, Schedule(h, job));
    }

    private static StoredJobOptions Row(ProbeJob job, string cron)
    {
        return new StoredJobOptions { JobName = job.Name, CronSchedule = cron, CronTimeZone = "UTC", Version = 1 };
    }

    private static Dictionary<string, string?> Settings(ProbeJob job, string cron, string zone = "UTC")
    {
        return new Dictionary<string, string?>
        {
            [$"SchedulerJobs:{job.Name}:CronSchedule"] = cron,
            [$"SchedulerJobs:{job.Name}:CronTimeZone"] = zone
        };
    }

    private static SchedulerHarness Host(
        ISchedulerOptionsStore? store,
        ProbeJob job,
        string cron = Configured,
        string zone = "UTC",
        Seam? seam = null)
    {
        return SchedulerHarness.Create(
            s =>
            {
                s.AddScheduler(b =>
                {
                    if (store != null)
                    {
                        b.UseOptionsStore(_ => store);
                    }

                    b.AddJob(_ => job, jobName: job.Name);
                });

                // registered after the store binding, so it runs after the row was applied.
                if (seam != null)
                {
                    s.AddSingleton<IPostConfigureOptions<SchedulerOptions>>(seam);
                }
            },
            Settings(job, cron, zone));
    }

    private static IScheduleEditor Editor(SchedulerHarness h)
    {
        return h.Services.GetRequiredService<IScheduleEditor>();
    }

    private static string Schedule(SchedulerHarness h, ProbeJob job)
    {
        return h.Services.GetRequiredService<ISchedulerMonitor>().GetJob(job.Name)!.CronSchedule;
    }

    private sealed class Seam(string jobName) : IPostConfigureOptions<SchedulerOptions>
    {
        public Action? Applied { get; set; }

        public void PostConfigure(string? name, SchedulerOptions options)
        {
            if (name == jobName)
            {
                Applied?.Invoke();
            }
        }
    }

    /// <summary>A store for one job that is safe for concurrent calls.</summary>
    private sealed class ConcurrentStore(StoredJobOptions row) : ISchedulerOptionsStore
    {
        private readonly object _gate = new();
        private CancellationTokenSource _changed = new();

        public StoredJobOptions? Get(string jobName)
        {
            lock (_gate)
            {
                return Copy();
            }
        }

        public StoredJobOptions GetOrAdd(StoredJobOptions seed)
        {
            return Get(seed.JobName)!;
        }

        public StoredJobOptions SaveSchedule(StoredJobOptions options)
        {
            return Write(r =>
            {
                r.CronSchedule = options.CronSchedule;
                r.CronTimeZone = options.CronTimeZone;
            });
        }

        public StoredJobOptions SavePaused(StoredJobOptions options)
        {
            return Write(r => r.IsPaused = options.IsPaused);
        }

        public IChangeToken GetChangeToken()
        {
            lock (_gate)
            {
                return new CancellationChangeToken(_changed.Token);
            }
        }

        // an edit by another instance, followed by the poll that finds it.
        public void ChangeSchedule(string jobName, string cron)
        {
            Write(r => r.CronSchedule = cron);

            CancellationTokenSource fired;

            lock (_gate)
            {
                fired = _changed;
                _changed = new CancellationTokenSource();
            }

            fired.Cancel();
        }

        private StoredJobOptions Write(Action<StoredJobOptions> change)
        {
            lock (_gate)
            {
                change(row);
                row.Version++;

                return Copy();
            }
        }

        private StoredJobOptions Copy()
        {
            return new StoredJobOptions
            {
                JobName = row.JobName,
                CronSchedule = row.CronSchedule,
                CronTimeZone = row.CronTimeZone,
                IsPaused = row.IsPaused,
                Version = row.Version
            };
        }
    }

    /// <summary>A store with field-level writes; rows are changed "by another instance" with <see cref="Change"/>.</summary>
    private sealed class FakeStore : ISchedulerOptionsStore
    {
        public const string Failure = "store is down";

        private FakeToken _token = new FakeToken();

        public FakeStore(params StoredJobOptions[] rows)
        {
            foreach (var row in rows)
            {
                Rows[row.JobName] = row;
            }
        }

        public Dictionary<string, StoredJobOptions> Rows { get; } = new();

        public List<StoredJobOptions> ScheduleSaves { get; } = new();

        public int GetOrAddCalls { get; private set; }

        public int SavePausedCalls { get; private set; }

        public bool ThrowOnSaveSchedule { get; set; }

        public bool ThrowOnSavePaused { get; set; }

        public Func<StoredJobOptions, StoredJobOptions>? PausedResult { get; set; }

        public Action? ScheduleSaved { get; set; }

        public StoredJobOptions? Get(string jobName)
        {
            return Rows.TryGetValue(jobName, out var row) ? Copy(row) : null;
        }

        public StoredJobOptions GetOrAdd(StoredJobOptions seed)
        {
            GetOrAddCalls++;

            if (!Rows.ContainsKey(seed.JobName))
            {
                var row = Copy(seed);
                row.Version = 1;
                Rows[seed.JobName] = row;
            }

            return Get(seed.JobName)!;
        }

        public StoredJobOptions SaveSchedule(StoredJobOptions options)
        {
            if (ThrowOnSaveSchedule)
            {
                throw new InvalidOperationException(Failure);
            }

            ScheduleSaves.Add(Copy(options));

            var saved = Save(options, row =>
            {
                row.CronSchedule = options.CronSchedule;
                row.CronTimeZone = options.CronTimeZone;
            });
            ScheduleSaved?.Invoke();

            return saved;
        }

        public StoredJobOptions SavePaused(StoredJobOptions options)
        {
            SavePausedCalls++;

            if (ThrowOnSavePaused)
            {
                throw new InvalidOperationException(Failure);
            }

            var saved = Save(options, row => row.IsPaused = options.IsPaused);

            return PausedResult?.Invoke(saved) ?? saved;
        }

        public IChangeToken GetChangeToken()
        {
            return _token;
        }

        public void Change(string jobName, Action<StoredJobOptions> change)
        {
            change(Rows[jobName]);
            Rows[jobName].Version++;
            Fire();
        }

        public void Fire()
        {
            var fired = _token;
            _token = new FakeToken();
            fired.Fire();
        }

        // subscribers re-register in the order they run, so the order stays reversed for later signals.
        public void ReverseSubscribers()
        {
            _token.Callbacks.Reverse();
        }

        private static StoredJobOptions Copy(StoredJobOptions row)
        {
            return new StoredJobOptions
            {
                JobName = row.JobName,
                CronSchedule = row.CronSchedule,
                CronTimeZone = row.CronTimeZone,
                CronJitterSeed = row.CronJitterSeed,
                RunImmediately = row.RunImmediately,
                OverlapPolicy = row.OverlapPolicy,
                UseScopePerRun = row.UseScopePerRun,
                IsPaused = row.IsPaused,
                Version = row.Version
            };
        }

        private StoredJobOptions Save(StoredJobOptions options, Action<StoredJobOptions> update)
        {
            if (Rows.TryGetValue(options.JobName, out var row))
            {
                update(row);
                row.Version++;
            }
            else
            {
                row = Copy(options);
                row.Version = 1;
                Rows[row.JobName] = row;
            }

            return Copy(row);
        }

        private sealed class FakeToken : IChangeToken
        {
            public List<(Action<object?> Callback, object? State)> Callbacks { get; } = new();

            public bool HasChanged { get; private set; }

            public bool ActiveChangeCallbacks => true;

            public IDisposable RegisterChangeCallback(Action<object?> callback, object? state)
            {
                var entry = (callback, state);
                Callbacks.Add(entry);

                return new Registration(() => Callbacks.Remove(entry));
            }

            public void Fire()
            {
                HasChanged = true;

                foreach (var (callback, state) in Callbacks.ToArray())
                {
                    callback(state);
                }
            }

            private sealed class Registration(Action dispose) : IDisposable
            {
                public void Dispose()
                {
                    dispose();
                }
            }
        }
    }
}
