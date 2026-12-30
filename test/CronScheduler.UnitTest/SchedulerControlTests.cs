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

public class SchedulerControlTests
{
    [Fact]
    public async Task Unknown_Names_Are_Rejected()
    {
        await using var h = SchedulerHarness.Create(Instance(new ProbeJob()));

        Assert.False(await h.Control.TriggerAsync("nope", TestContext.Current.CancellationToken));
        Assert.False(h.Control.Pause("nope"));
        Assert.False(h.Control.Resume("nope"));
    }

    [Fact]
    public async Task Trigger_Runs_A_Known_Job_And_Honors_A_Cancelled_Token()
    {
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(Instance(job));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => h.Control.TriggerAsync(job.Name, new CancellationToken(true)));
        Assert.Equal(0, job.Runs);

        Assert.True(await h.Control.TriggerAsync(job.Name, TestContext.Current.CancellationToken));
        await UntilAsync(() => job.Runs == 1);
    }

    [Fact]
    public async Task Paused_Job_Skips_Cron_Runs_And_Resume_Does_Not_Replay()
    {
        var job = new ProbeJob();
        var sentinel = new ProbeJob();
        await using var h = SchedulerHarness.Create(s =>
        {
            Instance(job)(s);
            s.AddSingleton<IScheduledJob>(sentinel);
            s.Configure(sentinel.Name, Cron());
        });
        await h.StartAsync();

        Assert.True(h.Control.Pause(job.Name));
        await h.AdvanceUntilAsync(() => sentinel.Runs == 3);
        await SettleAsync();
        Assert.Equal(0, job.Runs);

        Assert.True(h.Control.Resume(job.Name));
        await SettleAsync();
        Assert.Equal(0, job.Runs);

        await h.AdvanceUntilAsync(() => job.Runs == 1);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 0, 4, 0, TimeSpan.Zero), job.Contexts.Single().ScheduledTime);
    }

    [Fact]
    public async Task An_Immediate_Run_That_Never_Started_Stays_Due_After_Resume()
    {
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(Instance(job, Cron("0 0 * * *", o => o.RunImmediately = true)));
        Assert.True(h.Control.Pause(job.Name));
        await h.StartAsync();
        Assert.Equal(0, job.Runs);

        h.Control.Resume(job.Name);

        await UntilAsync(() => job.Runs == 1);
        Assert.Equal(JobTrigger.Immediate, job.Contexts.Single().Trigger);
    }

    [Fact]
    public async Task QueueOne_Cron_Run_Pending_At_Pause_Is_Dropped_Even_If_Resumed_At_Once()
    {
        var job = new ProbeJob();
        await using var h = await WithPendingCronRunAsync(job);

        h.Control.Pause(job.Name);
        h.Control.Resume(job.Name);
        job.Release();

        await UntilAsync(() => job.Active == 0);
        await SettleAsync();
        Assert.Equal(1, job.Runs);
    }

    [Fact]
    public async Task Manual_Trigger_Is_Accepted_Right_After_Pause_Dropped_The_Cron_Run_And_Runs()
    {
        var job = new ProbeJob();
        await using var h = await WithPendingCronRunAsync(job);

        h.Control.Pause(job.Name);
        Assert.True(await h.Control.TriggerAsync(job.Name, TestContext.Current.CancellationToken));
        job.Release();

        // the pending manual run launches although the job is still paused.
        await UntilAsync(() => job.Runs == 2 && job.Active == 0);
        Assert.Equal(JobTrigger.Manual, job.Contexts.Last().Trigger);
    }

    [Fact]
    public async Task Manual_Run_Pending_At_Pause_Survives_And_Launches()
    {
        var job = new ProbeJob();
        job.Block();
        await using var h = SchedulerHarness.Create(Instance(job, Cron("0 0 * * *", o => o.OverlapPolicy = OverlapPolicy.QueueOne)));
        await h.StartAsync();
        Assert.True(await h.Control.TriggerAsync(job.Name, TestContext.Current.CancellationToken));
        await UntilAsync(() => job.Runs == 1);
        Assert.True(await h.Control.TriggerAsync(job.Name, TestContext.Current.CancellationToken));
        h.Control.Pause(job.Name);
        job.Release();
        await UntilAsync(() => job.Runs == 2 && job.Active == 0);
    }

    [Fact]
    public async Task Remove_Forgets_The_Paused_State()
    {
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(Instance(job));
        var control = h.Services.GetRequiredService<SchedulerControl>();
        control.Pause(job.Name);

        h.Registration.Remove(job.Name);

        Assert.False(control.IsPaused(job.Name));
    }

    private static async Task<SchedulerHarness> WithPendingCronRunAsync(ProbeJob job)
    {
        job.Block();
        var h = SchedulerHarness.Create(Instance(job, Cron(EveryMinute, o => o.OverlapPolicy = OverlapPolicy.QueueOne)));
        await h.StartAsync();
        await h.Control.TriggerAsync(job.Name, TestContext.Current.CancellationToken);
        await UntilAsync(() => job.Runs == 1);
        await h.AdvanceUntilAsync(() => h.Logs.Entries.Any(e => e.Message.Contains("One run is queued")), "the queued cron run");

        return h;
    }
}
