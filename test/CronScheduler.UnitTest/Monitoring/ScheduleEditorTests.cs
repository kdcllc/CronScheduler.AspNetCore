using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Internal;
using CronScheduler.Extensions.Monitoring;
using CronScheduler.Extensions.Scheduler;
using CronScheduler.UnitTest.TestJobs;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using Xunit;

using static CronScheduler.UnitTest.TestJobs.SchedulerHarness;

namespace CronScheduler.UnitTest.Monitoring;

public class ScheduleEditorTests
{
    [Theory]
    [InlineData("", null, "empty")]
    [InlineData("  ", null, "empty")]
    [InlineData(null, null, "empty")]
    [InlineData("61 * * * *", null, "invalid")]
    [InlineData("* * * * *", "No/Zone", "Unknown CronTimeZone 'No/Zone'")]
    [InlineData("0 0 30 2 *", null, "no future occurrence")]
    public async Task Bad_Input_Fails_And_Leaves_The_Job_Unchanged(string? cron, string? zone, string error)
    {
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(Instance(job));
        var editor = Editor(h);
        var wrapper = h.Registration.Jobs[job.Name];
        var raised = 0;
        editor.ScheduleChanged += (_, _) => raised++;

        foreach (var result in new[] { editor.Validate(cron!, zone), editor.UpdateSchedule(job.Name, cron!, zone) })
        {
            Assert.False(result.Succeeded);
            Assert.Contains(error, result.Error);
            Assert.Empty(result.NextOccurrences);
        }

        Assert.Same(wrapper, h.Registration.Jobs[job.Name]);
        Assert.False(Monitor(h).GetJob(job.Name)!.ScheduleOverridden);
        Assert.Equal(0, raised);
    }

    [Theory]
    [InlineData("nope")]
    [InlineData(null)]
    public async Task Unknown_Job_Fails(string? name)
    {
        await using var h = SchedulerHarness.Create(s => s.AddScheduler());

        var result = Editor(h).UpdateSchedule(name!, EveryMinute, null);

        Assert.False(result.Succeeded);
        Assert.Equal($"Unknown job '{name}'.", result.Error);
    }

    [Fact]
    public async Task Validate_Previews_Occurrences()
    {
        await using var h = SchedulerHarness.Create(s => s.AddScheduler());
        var editor = Editor(h);

        var seconds = editor.Validate("*/10 * * * * *", "UTC", 2);

        Assert.True(seconds.Succeeded);
        Assert.Null(seconds.Error);
        var first = new DateTimeOffset(2026, 1, 1, 0, 0, 40, TimeSpan.Zero);
        Assert.Equal(new[] { first, first.AddSeconds(10) }, seconds.NextOccurrences);
        Assert.Equal(5, editor.Validate("H * * * *", null).NextOccurrences.Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => editor.Validate(EveryMinute, null, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => editor.Validate(EveryMinute, null, 101));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Edit_Without_A_Zone_Keeps_The_Zone_Of_The_Job(string? omitted)
    {
        var zone = OtherZone();
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(Instance(job, Cron(EveryMinute, o => o.CronTimeZone = zone.Id)));
        var editor = Editor(h);
        var events = new List<ScheduleChangedEventArgs>();
        editor.ScheduleChanged += (_, e) => events.Add(e);

        var result = editor.UpdateSchedule(job.Name, "0 12 * * *", omitted);

        var next = Cronos.CronExpression.Parse("0 12 * * *").GetNextOccurrence(h.Time.GetUtcNow(), zone)!.Value;
        Assert.True(result.Succeeded);
        Assert.Equal(zone.Id, result.CronTimeZone);
        Assert.Equal(next, result.NextOccurrences[0]);
        Assert.Equal(zone.Id, Assert.Single(events).NewCronTimeZone);
        Assert.Same(zone, h.Registration.Jobs[job.Name].TimeZoneInfo);
        Assert.Equal(zone.Id, Monitor(h).GetJob(job.Name)!.CronTimeZone);
        Assert.Equal(next, Monitor(h).GetJob(job.Name)!.NextRunTime);

        var unknown = editor.UpdateSchedule(job.Name, EveryMinute, "No/Zone");

        Assert.False(unknown.Succeeded);
        Assert.Null(unknown.CronTimeZone);
        Assert.Equal("0 12 * * *", Monitor(h).GetJob(job.Name)!.CronSchedule);
        Assert.Equal(zone.Id, Monitor(h).GetJob(job.Name)!.CronTimeZone);
        Assert.Equal(TimeZoneInfo.Local.Id, editor.Validate(EveryMinute, null).CronTimeZone);
    }

    [Fact]
    public async Task Edit_Without_A_Zone_Reuses_The_Zone_Object_Of_The_Job()
    {
        // unknown to the system, so a lookup by id cannot return it.
        var zone = TimeZoneInfo.CreateCustomTimeZone("Test/Custom", TimeSpan.FromHours(3), "Custom", "Custom");
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(Instance(job));
        Assert.True(((SchedulerRegistration)h.Registration).TryReschedule(
            job.Name, EveryMinute, zone, (_, _) => Cronos.CronExpression.Parse(EveryMinute), out _));

        var result = Editor(h).UpdateSchedule(job.Name, "0 12 * * *", null);

        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(zone.Id, result.CronTimeZone);
        Assert.Same(zone, h.Registration.Jobs[job.Name].TimeZoneInfo);
    }

    [Fact]
    public async Task Edit_Without_A_Zone_Keeps_A_Zone_Set_While_The_Edit_Was_Under_Way()
    {
        var zone = OtherZone();
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(Instance(job));
        var editor = (ScheduleEditor)Editor(h);
        var events = new List<ScheduleChangedEventArgs>();
        editor.ScheduleChanged += (_, e) => events.Add(e);

        // a reload that lands after the input was read and before the edit is applied.
        editor.Rescheduling = () => Assert.True(h.Registration.AddOrUpdate(
            job.Name, job, new SchedulerOptions { CronSchedule = EveryMinute, CronTimeZone = zone.Id }));

        var result = editor.UpdateSchedule(job.Name, "0 12 * * *", null);

        Assert.True(result.Succeeded);
        Assert.Equal(zone.Id, result.CronTimeZone);
        Assert.Equal(zone.Id, Monitor(h).GetJob(job.Name)!.CronTimeZone);
        var args = Assert.Single(events);
        Assert.Equal(zone.Id, args.OldCronTimeZone);
        Assert.Equal(zone.Id, args.NewCronTimeZone);
    }

    [Fact]
    public async Task Update_With_No_Future_Occurrence_At_Apply_Time_Says_So()
    {
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(Instance(job));
        var wrapper = h.Registration.Jobs[job.Name];

        // the preview clock has occurrences left; the clock of the apply step has none.
        var editor = new ScheduleEditor(h.Registration, new RecordingTime(), NullLogger<ScheduleEditor>.Instance);
        h.Time.SetUtcNow(new DateTimeOffset(9999, 12, 31, 23, 59, 0, TimeSpan.Zero));

        var result = editor.UpdateSchedule(job.Name, "0 5 * * *", "UTC");

        Assert.False(result.Succeeded);
        Assert.Equal("CronSchedule '0 5 * * *' has no future occurrence.", result.Error);
        Assert.Same(wrapper, h.Registration.Jobs[job.Name]);
    }

    [Fact]
    public async Task TryReschedule_Rejects_An_Expression_That_Never_Occurs()
    {
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(Instance(job));
        var wrapper = h.Registration.Jobs[job.Name];

        var applied = ((SchedulerRegistration)h.Registration).TryReschedule(
            job.Name, "0 0 30 2 *", TimeZoneInfo.Utc, (_, _) => Cronos.CronExpression.Parse("0 0 30 2 *"), out var change);

        Assert.False(applied);
        Assert.True(change.Known);
        Assert.True(change.NoFutureOccurrence);
        Assert.Same(wrapper, h.Registration.Jobs[job.Name]);
        Assert.False(Monitor(h).GetJob(job.Name)!.ScheduleOverridden);
    }

    [Fact]
    public async Task Edit_Without_A_Zone_Keeps_The_Zone_Of_An_Unscheduled_Job()
    {
        var zone = OtherZone();
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(s => s.AddScheduler());
        var options = new SchedulerOptions { CronSchedule = "0 0 30 2 *", CronTimeZone = zone.Id };
        Assert.False(h.Registration.AddOrUpdate(job.Name, job, options));

        var result = Editor(h).UpdateSchedule(job.Name, EveryMinute, null);

        Assert.True(result.Succeeded);
        Assert.Equal(zone.Id, result.CronTimeZone);
        Assert.Equal(zone.Id, Monitor(h).GetJob(job.Name)!.CronTimeZone);
    }

    [Fact]
    public async Task Jitter_Needs_The_Seed_Of_The_Job_And_The_Seed_Is_Kept()
    {
        var plain = new ProbeJob();
        var seeded = new ProbeJob();
        await using var h = SchedulerHarness.Create(s =>
        {
            Instance(plain)(s);
            s.AddSingleton<IScheduledJob>(seeded);
            s.Configure(seeded.Name, Cron(EveryMinute, o => o.CronJitterSeed = 42));
        });
        var editor = Editor(h);

        Assert.False(editor.UpdateSchedule(plain.Name, "H * * * *", "UTC").Succeeded);
        Assert.Equal(EveryMinute, Monitor(h).GetJob(plain.Name)!.CronSchedule);

        var expected = Cronos.CronExpression.Parse("H * * * *", Cronos.CronFormat.Standard, 42)
            .GetNextOccurrence(h.Time.GetUtcNow(), TimeZoneInfo.Utc);

        for (var i = 0; i < 2; i++)
        {
            Assert.True(editor.UpdateSchedule(seeded.Name, "H * * * *", "UTC").Succeeded);
            Assert.Equal(expected, Monitor(h).GetJob(seeded.Name)!.NextRunTime);
        }
    }

    [Fact]
    public async Task Edit_Wakes_The_Loop_Which_Runs_At_The_New_Time_Only()
    {
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(Instance(job));
        var editor = Editor(h);
        await h.StartAsync();
        var sleeps = h.Time.DueTimes.Count;

        Assert.True(editor.UpdateSchedule(job.Name, "45 * * * * *", "UTC").Succeeded);

        // the clock has not moved: only a wake makes the loop sleep again, until the new time.
        await UntilAsync(() => h.Time.DueTimes.Skip(sleeps).Contains(TimeSpan.FromSeconds(15)), "the woken loop");
        sleeps = h.Time.DueTimes.Count;
        h.Time.Advance(TimeSpan.FromSeconds(15));
        await UntilAsync(() => Monitor(h).GetJob(job.Name)!.TotalRuns == 1, "the run at the new time");
        await UntilAsync(() => h.Time.DueTimes.Count > sleeps, "the sleep after the run");

        // the old time, 00:01:00. A wake makes the loop do a pass now; a new sleep means the pass is done,
        // and a run started by the pass is counted as active before that.
        h.Time.Advance(TimeSpan.FromSeconds(15));
        sleeps = h.Time.DueTimes.Count;
        ((SchedulerRegistration)h.Registration).Wake();
        await UntilAsync(() => h.Time.DueTimes.Count > sleeps, "the pass at the old time");

        var snapshot = Monitor(h).GetJob(job.Name)!;
        Assert.Equal(0, snapshot.ActiveRunCount);
        Assert.Equal(1, snapshot.TotalRuns);
        Assert.Equal(1, job.Runs);
    }

    [Fact]
    public async Task Edit_Keeps_Job_Policy_Pause_History_And_InFlight_Run()
    {
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(Instance(job, Cron(EveryMinute, o => o.OverlapPolicy = OverlapPolicy.Allow)));
        var editor = Editor(h);
        var monitor = Monitor(h);
        await h.StartAsync();
        job.Block();
        Assert.True(await h.Control.TriggerAsync(job.Name, TestContext.Current.CancellationToken));
        await UntilAsync(() => job.Runs == 1);
        Assert.True(h.Control.Pause(job.Name));
        var events = new List<ScheduleChangedEventArgs>();
        var seenInHandler = string.Empty;
        editor.ScheduleChanged += (_, e) =>
        {
            events.Add(e);

            // another thread can read the job, so no lock is held while the event is raised.
            var read = Task.Run(() => monitor.GetJob(e.JobName)!.CronSchedule);
            seenInHandler = read.Wait(TimeSpan.FromSeconds(5)) ? read.Result : "blocked";
        };

        var result = editor.UpdateSchedule(job.Name, "0 5 * * *", "UTC");

        Assert.True(result.Succeeded);
        Assert.Equal(5, result.NextOccurrences.Count);
        var args = Assert.Single(events);
        Assert.Equal(job.Name, args.JobName);
        Assert.Equal(EveryMinute, args.OldCronSchedule);
        Assert.Equal("0 5 * * *", args.NewCronSchedule);
        Assert.Equal(TimeZoneInfo.Utc.Id, args.OldCronTimeZone);
        Assert.Equal(TimeZoneInfo.Utc.Id, args.NewCronTimeZone);
        Assert.Equal("0 5 * * *", seenInHandler);
        var snapshot = monitor.GetJob(job.Name)!;
        Assert.Same(job, h.Registration.Jobs[job.Name].ScheduledJob);
        Assert.Equal(OverlapPolicy.Allow, snapshot.OverlapPolicy);
        Assert.True(snapshot.IsPaused);
        Assert.True(snapshot.IsRunning);
        Assert.True(snapshot.ScheduleOverridden);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 5, 0, 0, TimeSpan.Zero), snapshot.NextRunTime);
        Assert.Single(monitor.GetRuns(job.Name));
        job.Release();
        await UntilAsync(() => monitor.GetJob(job.Name)!.TotalRuns == 1);
    }

    [Fact]
    public async Task Throwing_Handler_Is_Logged_And_Does_Not_Fail_The_Update()
    {
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(Instance(job));
        var editor = Editor(h);
        var second = 0;
        editor.ScheduleChanged += (_, _) => throw new InvalidOperationException("handler");
        editor.ScheduleChanged += (_, _) => second++;

        Assert.True(editor.UpdateSchedule(job.Name, "0 5 * * *", "UTC").Succeeded);

        Assert.Equal(1, second);
        var entry = Assert.Single(h.Logs.Entries, e => e.Message.Contains("ScheduleChanged handler failed"));
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Equal("handler", entry.Exception!.Message);
    }

    [Fact]
    public async Task Reload_Of_An_AddJob_Job_Replaces_The_Edit()
    {
        const string key = "SchedulerJobs:ScopedJob:CronSchedule";
        await using var h = SchedulerHarness.Create(
            s =>
            {
                s.AddSingleton<Journal>();
                s.AddSingleton<Dependency>();
                s.AddScheduler(b =>
                {
                    b.AddJob<ScopedJob>();
                    return;
                });
            },
            new Dictionary<string, string?> { [key] = EveryMinute });
        var monitor = Monitor(h);

        Assert.True(Editor(h).UpdateSchedule("ScopedJob", "0 5 * * *", "UTC").Succeeded);
        Assert.True(monitor.GetJob("ScopedJob")!.ScheduleOverridden);

        h.Configuration[key] = "0 6 * * *";
        h.Configuration.Reload();

        var snapshot = monitor.GetJob("ScopedJob")!;
        Assert.False(snapshot.ScheduleOverridden);
        Assert.Equal("0 6 * * *", snapshot.CronSchedule);
    }

    [Fact]
    public async Task A_Job_Without_A_Schedule_Can_Be_Given_One_And_AddOrUpdate_Replaces_It()
    {
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(s => s.AddScheduler());
        var options = new SchedulerOptions { CronSchedule = "0 0 30 2 *", OverlapPolicy = OverlapPolicy.QueueOne };
        Assert.False(h.Registration.AddOrUpdate(job.Name, job, options));

        Assert.True(Editor(h).UpdateSchedule(job.Name, EveryMinute, "UTC").Succeeded);
        Assert.Equal(OverlapPolicy.QueueOne, Monitor(h).GetJob(job.Name)!.OverlapPolicy);

        options.CronSchedule = "0 6 * * *";
        Assert.True(h.Registration.AddOrUpdate(job.Name, job, options));
        Assert.False(Monitor(h).GetJob(job.Name)!.ScheduleOverridden);
    }

    [Fact]
    public async Task Remove_Racing_An_Edit_Lets_A_Later_Add_Run_Immediately()
    {
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(Instance(job));
        var registration = (SchedulerRegistration)h.Registration;
        var remove = new Thread(() => registration.Remove(job.Name));

        // parse runs under the publish gate: Remove is started there and has to wait for the edit.
        Assert.True(registration.TryReschedule(
            job.Name,
            EveryMinute,
            TimeZoneInfo.Utc,
            (_, _) =>
            {
                remove.Start();

                while (remove.IsAlive && (remove.ThreadState & ThreadState.WaitSleepJoin) == 0)
                {
                    Thread.Yield();
                }

                return Cronos.CronExpression.Parse(EveryMinute);
            },
            out _));
        Assert.True(remove.Join(TimeSpan.FromSeconds(8)));
        Assert.Empty(registration.Jobs);

        var options = new SchedulerOptions { CronSchedule = EveryMinute, RunImmediately = true };
        Assert.True(registration.AddOrUpdate(job.Name, job, options));

        Assert.True(registration.Jobs[job.Name].IsImmediatePending);
    }

    [Theory]
    [InlineData("bad")]
    [InlineData("")]
    public async Task Failed_Update_Leaves_The_Job_Unchanged(string cron)
    {
        var journal = new Journal();
        await using var h = SchedulerHarness.Create(s =>
        {
            s.AddSingleton(journal);
            s.AddScoped<Dependency>();
            s.AddScheduler(b =>
            {
                b.AddJob<ScopedJob>(configure: Cron("0 0 1 1 *"));
                return;
            });
        });
        var registration = (SchedulerRegistration)h.Registration;
        var job = registration.Jobs["ScopedJob"].ScheduledJob;
        var options = new SchedulerOptions { CronSchedule = cron, UseScopePerRun = false };

        // after the start, so the startup validation does not see the failed updates.
        await h.StartAsync();

        foreach (var candidate in new[] { job, new ProbeJob("ScopedJob") })
        {
            var added = true;
            var error = Record.Exception(() => added = registration.AddOrUpdate("ScopedJob", candidate, options));

            // an empty schedule is refused; an unparsable one throws.
            Assert.Equal(cron.Length == 0, error == null);
            Assert.Equal(cron.Length != 0, added);
        }

        Assert.Same(job, registration.RegisteredJobs["ScopedJob"]);
        Assert.True(Monitor(h).GetJob("ScopedJob")!.UseScopePerRun);

        for (var run = 1; run <= 2; run++)
        {
            Assert.True(await h.Control.TriggerAsync("ScopedJob", TestContext.Current.CancellationToken));
            await UntilAsync(() => Monitor(h).GetJob("ScopedJob")!.TotalRuns == run && !Monitor(h).GetJob("ScopedJob")!.IsRunning);
        }

        Assert.Equal(2, journal.Dependencies.Distinct().Count());
    }

    // neither UTC nor the zone of the host, so a fallback to either is seen.
    private static TimeZoneInfo OtherZone()
    {
        return TimeZoneInfo.FindSystemTimeZoneById(
            new[] { "Pacific/Kiritimati", "Asia/Kathmandu" }.First(id => id != TimeZoneInfo.Local.Id));
    }

    private static IScheduleEditor Editor(SchedulerHarness h)
    {
        return h.Services.GetRequiredService<IScheduleEditor>();
    }

    private static ISchedulerMonitor Monitor(SchedulerHarness h)
    {
        return h.Services.GetRequiredService<ISchedulerMonitor>();
    }
}
