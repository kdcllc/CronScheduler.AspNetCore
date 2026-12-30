using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.BackgroundTask;
using CronScheduler.Extensions.Internal;
using CronScheduler.Extensions.Scheduler;
using CronScheduler.UnitTest.TestJobs;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Xunit;

using static CronScheduler.UnitTest.TestJobs.SchedulerHarness;

namespace CronScheduler.UnitTest;

public class ScheduleTimingTests
{
    private const string Key = "SchedulerJobs:ProbeJob:";

    [Fact]
    public async Task A_One_Hour_Jump_Does_Not_Replay_Missed_Occurrences()
    {
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(Instance(job));
        await h.StartAsync();

        h.Time.Advance(TimeSpan.FromHours(1));
        await UntilAsync(() => job.Runs == 1);
        await SettleAsync();
        Assert.Equal(1, job.Runs);

        await h.AdvanceUntilAsync(() => job.Runs == 2);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 1, 1, 0, TimeSpan.Zero), job.Contexts.Last().ScheduledTime);
    }

    [Fact]
    public async Task RunImmediately_Does_Not_Run_Again_On_Reload_Or_AddOrUpdate()
    {
        var job = new ProbeJob("ProbeJob");
        await using var h = Configured(job, "0 0 * * *", runImmediately: true);
        await h.StartAsync();
        await UntilAsync(() => job.Runs == 1);

        Reload(h, "0 12 * * *");
        Assert.True(h.Registration.AddOrUpdate(job));
        h.Time.Advance(TimeSpan.FromSeconds(31));
        await SettleAsync();

        Assert.Equal(1, job.Runs);
    }

    [Theory]
    [InlineData("not a cron")]
    [InlineData("")]
    public async Task Invalid_Reload_Keeps_The_Previous_Schedule(string bad)
    {
        var job = new ProbeJob("ProbeJob");
        await using var h = Configured(job, EveryMinute);
        var before = h.Registration.Jobs[job.Name];

        Reload(h, bad);

        Assert.Same(before, h.Registration.Jobs[job.Name]);
        Assert.Contains(h.Logs.Entries, e => e.Message.Contains("could not reload"));
    }

    [Fact]
    public async Task Reload_To_An_Expression_Without_Future_Drops_The_Schedule_And_A_Fix_Restores_It()
    {
        var job = new ProbeJob("ProbeJob");
        await using var h = Configured(job, EveryMinute);

        Reload(h, "0 0 30 2 *");

        Assert.False(h.Registration.Jobs.ContainsKey(job.Name));
        Assert.Contains(h.Logs.Entries, e => e.Level == LogLevel.Error && e.Message.Contains("no future occurrence"));

        Reload(h, EveryMinute);
        Assert.True(h.Registration.Jobs.ContainsKey(job.Name));
    }

    [Fact]
    public async Task Remove_And_Reload_Wake_The_Loop()
    {
        var job = new ProbeJob("ProbeJob");
        await using var h = Configured(job, EveryMinute);
        var registration = (SchedulerRegistration)h.Registration;

        var token = registration.GetWakeToken();
        Reload(h, "0 0 * * *");
        Assert.True(token.IsCancellationRequested);

        token = registration.GetWakeToken();
        Assert.True(registration.Remove(job.Name));
        Assert.True(token.IsCancellationRequested);
    }

    [Fact]
    public async Task AddOrUpdate_Wakes_The_Sleeping_Loop_Without_Time_Passing()
    {
        await using var h = SchedulerHarness.Create(s => s.AddScheduler());
        await h.StartAsync();
        var added = new ProbeJob();

        h.Registration.AddOrUpdate(added, new SchedulerOptions { CronSchedule = "0 0 * * *", RunImmediately = true });

        await UntilAsync(() => added.Runs == 1, "the woken loop");
    }

    [Fact]
    public async Task Sleep_Is_Capped_At_Thirty_Seconds()
    {
        await using var h = SchedulerHarness.Create(Instance(new ProbeJob(), Cron("0 0 * * *")));

        await h.StartAsync();

        Assert.Equal(TimeSpan.FromSeconds(30), h.Time.DueTimes.First());
    }

    [Fact]
    public async Task Custom_Registration_Is_Polled_Every_Second()
    {
        var registration = new Moq.Mock<ISchedulerRegistration>();
        registration.SetupGet(r => r.Jobs).Returns(new Dictionary<string, SchedulerTaskWrapper>());
        await using var h = SchedulerHarness.Create(s =>
        {
            s.AddSingleton(registration.Object);
            s.AddScheduler();
        });

        await h.StartAsync();

        Assert.Equal(TimeSpan.FromSeconds(1), h.Time.DueTimes.First());
    }

    [Fact]
    public void A_Job_Due_Exactly_Now_Should_Run_Once()
    {
        var now = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var wrapper = new SchedulerTaskWrapper(Cronos.CronExpression.Parse(EveryMinute), new ProbeJob(), now, TimeZoneInfo.Utc);

        Assert.True(wrapper.ShouldRun(now));
        Assert.False(wrapper.ShouldRun(now.AddTicks(-1)));
        wrapper.LastRunTime = now;
        Assert.False(wrapper.ShouldRun(now));
    }

    [Fact]
    public async Task Reload_To_An_Unknown_Time_Zone_Keeps_The_Previous_Schedule()
    {
        var job = new ProbeJob("ProbeJob");
        await using var h = Configured(job, EveryMinute);
        var before = h.Registration.Jobs[job.Name];

        h.Configuration[Key + "CronTimeZone"] = "Nope/Zone";
        h.Configuration.Reload();

        Assert.Same(before, h.Registration.Jobs[job.Name]);
        Assert.Contains(h.Logs.Entries, e => e.Message.Contains("tried parse Nope/Zone"));
        Assert.Contains(h.Logs.Entries, e => e.Message.Contains("could not reload"));
    }

    [Fact]
    public async Task Reload_With_Unbindable_Options_Keeps_The_Schedule_And_A_Good_Reload_Applies()
    {
        var job = new ProbeJob("ProbeJob");
        await using var h = Configured(job, EveryMinute);
        var before = h.Registration.Jobs[job.Name];

        h.Configuration[Key + "OverlapPolicy"] = "Bogus";
        h.Configuration.Reload();

        Assert.Same(before, h.Registration.Jobs[job.Name]);
        Assert.Contains(h.Logs.Entries, e => e.Message.Contains("could not reload") && e.Exception != null);

        h.Configuration[Key + "OverlapPolicy"] = "Skip";
        Reload(h, "0 12 * * *");

        var after = h.Registration.Jobs[job.Name];
        Assert.NotSame(before, after);
        Assert.Equal(12, after.NextRunTime.Hour);
    }

    [Theory]
    [InlineData("not a cron")]
    [InlineData("")]
    public async Task RunImmediately_Runs_Once_For_The_First_Schedule_And_Again_Only_After_Remove(string bad)
    {
        await using var h = SchedulerHarness.Create(s => s.AddScheduler());
        await h.StartAsync();
        var job = new ProbeJob();
        var good = new SchedulerOptions { CronSchedule = "0 0 * * *", CronTimeZone = "UTC", RunImmediately = true };

        try
        {
            h.Registration.AddOrUpdate(job, new SchedulerOptions { CronSchedule = bad, RunImmediately = true });
        }
        catch (Cronos.CronFormatException)
        {
            // a bad cron throws; the test asserts the state afterwards.
        }

        Assert.False(h.Registration.Jobs.ContainsKey(job.Name));

        Assert.True(h.Registration.AddOrUpdate(job, good));
        await UntilAsync(() => job.Runs == 1, "the first immediate run");
        Assert.True(h.Registration.AddOrUpdate(job, good));
        await SettleAsync();
        Assert.Equal(1, job.Runs);

        Assert.True(h.Registration.Remove(job.Name));
        Assert.True(h.Registration.AddOrUpdate(job, good));
        await UntilAsync(() => job.Runs == 2, "the immediate run after Remove");
    }

    [Fact]
    public async Task RunImmediately_Does_Not_Run_Again_When_A_Dropped_Schedule_Is_Restored()
    {
        var job = new ProbeJob("ProbeJob");
        await using var h = Configured(job, "0 0 * * *", runImmediately: true);
        await h.StartAsync();
        await UntilAsync(() => job.Runs == 1);

        Reload(h, "0 0 30 2 *");
        Assert.False(h.Registration.Jobs.ContainsKey(job.Name));
        Reload(h, "0 0 * * *");
        Assert.True(h.Registration.Jobs.ContainsKey(job.Name));
        await SettleAsync();

        Assert.Equal(1, job.Runs);
    }

    [Fact]
    public async Task The_Loop_Logs_Once_When_The_Schedule_Has_No_Occurrence_Left()
    {
        const string yearly = "0 0 1 1 *";
        var expression = Cronos.CronExpression.Parse(yearly);

        // the last occurrence Cronos can return.
        var year = 2026;
        while (expression.GetNextOccurrence(new DateTimeOffset(year, 6, 1, 0, 0, 0, TimeSpan.Zero), TimeZoneInfo.Utc) != null)
        {
            year++;
        }

        var last = new DateTimeOffset(year, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(Instance(job, Cron(yearly)));
        h.Time.SetUtcNow(last.AddSeconds(-30));

        await h.StartAsync();
        Assert.Equal(last, h.Registration.Jobs[job.Name].NextRunTime);
        Assert.DoesNotContain(h.Logs.Entries, e => e.Message.Contains("no future occurrence"));

        await h.AdvanceUntilAsync(() => job.Runs == 1);
        h.Time.Advance(TimeSpan.FromMinutes(5));
        await SettleAsync();

        Assert.Equal(DateTimeOffset.MaxValue, h.Registration.Jobs[job.Name].NextRunTime);
        Assert.Single(h.Logs.Entries, e => e.Message.Contains("no future occurrence"));
    }

    [Fact]
    public async Task The_Loop_Forgets_The_Paused_Skips_Of_A_Removed_Job()
    {
        using var listener = new System.Diagnostics.Metrics.MeterListener
        {
            InstrumentPublished = (instrument, l) =>
            {
                if (instrument.Name == Extensions.Diagnostics.CronSchedulerDiagnostics.JobSkipped)
                {
                    l.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.Start();
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(Instance(job));
        await h.StartAsync();
        var service = h.Services.GetServices<IHostedService>().OfType<SchedulerHostedService>().Single();

        Assert.True(h.Control.Pause(job.Name));
        await h.AdvanceUntilAsync(() => service.HasPausedSkips(job.Name), "a paused skip entry");

        Assert.True(h.Registration.Remove(job.Name));
        await UntilAsync(() => !service.HasPausedSkips(job.Name), "the entry to be removed");
    }

    private static SchedulerHarness Configured(ProbeJob job, string cron, bool runImmediately = false)
    {
        var harness = SchedulerHarness.Create(
            s =>
            {
                s.AddScheduler();
                s.AddSingleton<IScheduledJob>(job);
                s.AddSchedulerOptionsBinding("SchedulerJobs:ProbeJob", job.Name, _ => { });
            },
            new Dictionary<string, string?>
            {
                [Key + "CronSchedule"] = cron,
                [Key + "CronTimeZone"] = "UTC",
                [Key + "RunImmediately"] = runImmediately.ToString(),
            });

        // builds the registration, which subscribes to reloads.
        _ = harness.Registration;

        return harness;
    }

    private static void Reload(SchedulerHarness h, string cron)
    {
        h.Configuration[Key + "CronSchedule"] = cron;
        h.Configuration.Reload();
    }
}
