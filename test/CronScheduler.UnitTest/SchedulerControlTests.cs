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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Paused_Job_Rejects_A_Cron_Start_But_Accepts_A_Manual_One(bool runActive)
    {
        var job = new ProbeJob();
        job.Block();
        await using var h = SchedulerHarness.Create(Instance(job, Cron("0 0 * * *", o => o.OverlapPolicy = OverlapPolicy.QueueOne)));
        var runner = h.Services.GetRequiredService<JobRunner>();
        var wrapper = h.Registration.Jobs[job.Name];

        if (runActive)
        {
            Assert.True(await h.Control.TriggerAsync(job.Name, TestContext.Current.CancellationToken));
            await UntilAsync(() => job.Runs == 1);
        }

        Assert.True(h.Control.Pause(job.Name));

        Assert.False(runner.TryStart(job.Name, wrapper, JobTrigger.Cron, h.Time.GetUtcNow(), CancellationToken.None));

        // with an active run, this takes the QueueOne slot that the cron request must not have used.
        Assert.True(runner.TryStart(job.Name, wrapper, JobTrigger.Manual, h.Time.GetUtcNow(), CancellationToken.None));
        job.Release();
        await UntilAsync(() => job.Runs == (runActive ? 2 : 1) && job.Active == 0);
        Assert.All(job.Contexts, c => Assert.Equal(JobTrigger.Manual, c.Trigger));
    }

    [Fact]
    public async Task Paused_Immediate_Start_Is_Rejected_And_Stays_Due_After_Resume()
    {
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(Instance(job, Cron("0 0 * * *", o => o.RunImmediately = true)));
        var runner = h.Services.GetRequiredService<JobRunner>();
        var wrapper = h.Registration.Jobs[job.Name];
        var scheduledTime = wrapper.NextRunTime;

        // what the scheduler loop does before it starts the run.
        wrapper.IsImmediatePending = false;
        wrapper.Increment();
        Assert.True(h.Control.Pause(job.Name));

        Assert.False(runner.TryStart(job.Name, wrapper, JobTrigger.Immediate, scheduledTime, CancellationToken.None));
        Assert.Equal(scheduledTime, wrapper.NextRunTime);
        Assert.Equal(default, wrapper.LastRunTime);

        Assert.True(h.Control.Resume(job.Name));
        Assert.True(wrapper.IsImmediatePending);
        Assert.True(wrapper.ShouldRun(h.Time.GetUtcNow()));
        Assert.Equal(0, job.Runs);
    }

    [Fact]
    public async Task A_Paused_Immediate_Rejection_Racing_Resume_Keeps_The_Run_Due()
    {
        var job = new ProbeJob();
        var time = new HookTime();
        await using var h = SchedulerHarness.Create(s =>
        {
            Instance(job, Cron("0 0 * * *", o => o.RunImmediately = true))(s);
            s.AddSingleton<TimeProvider>(time);
        });
        var runner = h.Services.GetRequiredService<JobRunner>();
        var wrapper = h.Registration.Jobs[job.Name];
        var scheduledTime = wrapper.NextRunTime;
        Assert.True(h.Control.Pause(job.Name));

        // what the scheduler loop does before it starts the run.
        wrapper.IsImmediatePending = false;
        wrapper.Increment();

        // the start saw the job paused, however Resume proceeds.
        runner.IsPaused = _ => true;
        var started = true;
        var start = new Thread(() => started = runner.TryStart(job.Name, wrapper, JobTrigger.Immediate, scheduledTime, CancellationToken.None))
        {
            IsBackground = true
        };

        // between the read of the flag and the write of NextRunTime in Resume.
        time.Hook = () => StartAndWaitUntilDoneOrBlocked(start);

        Assert.True(h.Control.Resume(job.Name));
        Assert.True(start.Join(TimeSpan.FromSeconds(8)));

        Assert.Null(time.Hook);
        Assert.False(started);
        Assert.True(wrapper.IsImmediatePending);
        Assert.True(wrapper.ShouldRun(time.GetUtcNow()));
    }

    [Fact]
    public async Task A_Reload_Before_A_Paused_Rejection_Keeps_The_Immediate_Run()
    {
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(Instance(job, Cron("0 0 * * *", o => o.RunImmediately = true)));
        var runner = h.Services.GetRequiredService<JobRunner>();
        var wrapper = h.Registration.Jobs[job.Name];
        var scheduledTime = wrapper.NextRunTime;

        wrapper.IsImmediatePending = false;
        wrapper.Increment();
        Assert.True(h.Control.Pause(job.Name));
        Assert.True(h.Registration.AddOrUpdate(job));
        var reloaded = h.Registration.Jobs[job.Name];
        Assert.NotSame(wrapper, reloaded);
        Assert.False(reloaded.IsImmediatePending);

        Assert.False(runner.TryStart(job.Name, wrapper, JobTrigger.Immediate, scheduledTime, CancellationToken.None));
        Assert.True(h.Control.Resume(job.Name));

        Assert.True(reloaded.IsImmediatePending);
        Assert.True(reloaded.ShouldRun(h.Time.GetUtcNow()));
    }

    [Fact]
    public async Task A_Paused_Rejection_While_A_Reload_Builds_The_Wrapper_Keeps_The_Immediate_Run()
    {
        var job = new ProbeJob();
        var time = new HookTime();
        await using var h = SchedulerHarness.Create(s =>
        {
            Instance(job, Cron("0 0 * * *", o => o.RunImmediately = true))(s);
            s.AddSingleton<TimeProvider>(time);
        });
        var runner = h.Services.GetRequiredService<JobRunner>();
        var wrapper = h.Registration.Jobs[job.Name];
        var scheduledTime = wrapper.NextRunTime;

        wrapper.IsImmediatePending = false;
        wrapper.Increment();
        Assert.True(h.Control.Pause(job.Name));
        var started = true;
        var start = new Thread(() => started = runner.TryStart(job.Name, wrapper, JobTrigger.Immediate, scheduledTime, CancellationToken.None))
        {
            IsBackground = true
        };
        time.Hook = () => StartAndWaitUntilDoneOrBlocked(start);

        Assert.True(h.Registration.AddOrUpdate(job));
        Assert.True(start.Join(TimeSpan.FromSeconds(8)));
        Assert.True(h.Control.Resume(job.Name));

        Assert.Null(time.Hook);
        Assert.False(started);
        var reloaded = h.Registration.Jobs[job.Name];
        Assert.NotSame(wrapper, reloaded);
        Assert.True(reloaded.IsImmediatePending);
        Assert.True(reloaded.ShouldRun(time.GetUtcNow()));
    }

    [Fact]
    public async Task Pause_Racing_Remove_Leaves_No_Paused_State()
    {
        await using var h = SchedulerHarness.Create(s => s.AddScheduler());
        var registrations = new RemovedAfterFirstLookup("gone", h);
        var runner = new JobRunner(registrations, h.Services, h.Services.GetRequiredService<ILogger<JobRunner>>());
        var control = new SchedulerControl(registrations, runner);

        Assert.False(control.Pause("gone"));
        Assert.False(control.IsPaused("gone"));
        Assert.Equal(2, registrations.Lookups);
    }

    // returns when the thread has ended or waits for a lock, so the interleaving does not depend on timing.
    private static void StartAndWaitUntilDoneOrBlocked(Thread thread)
    {
        thread.Start();

        while (thread.IsAlive && (thread.ThreadState & ThreadState.WaitSleepJoin) == 0)
        {
            Thread.Yield();
        }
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

    /// <summary>A fake clock that runs <see cref="Hook"/> once, on the next read of the time.</summary>
    private sealed class HookTime : Microsoft.Extensions.Time.Testing.FakeTimeProvider
    {
        public Action? Hook { get; set; }

        public override DateTimeOffset GetUtcNow()
        {
            var hook = Hook;
            Hook = null;
            hook?.Invoke();

            return base.GetUtcNow();
        }
    }

    /// <summary>Reports the job on the first lookup only, as if it was removed right after it.</summary>
    private sealed class RemovedAfterFirstLookup : ISchedulerRegistration
    {
        private readonly Dictionary<string, SchedulerTaskWrapper> _jobs;

        public RemovedAfterFirstLookup(string name, SchedulerHarness harness)
        {
            var wrapper = new SchedulerTaskWrapper(
                Cronos.CronExpression.Parse(EveryMinute), new ProbeJob(), harness.Time.GetUtcNow(), TimeZoneInfo.Utc);
            _jobs = new Dictionary<string, SchedulerTaskWrapper> { [name] = wrapper };
        }

        public int Lookups { get; private set; }

        public IReadOnlyDictionary<string, SchedulerTaskWrapper> Jobs =>
            ++Lookups == 1 ? _jobs : new Dictionary<string, SchedulerTaskWrapper>();

        public bool AddOrUpdate(IScheduledJob job, SchedulerOptions options)
        {
            throw new NotSupportedException();
        }

        public bool AddOrUpdate(string jobName, IScheduledJob job, SchedulerOptions options)
        {
            throw new NotSupportedException();
        }

        public bool AddOrUpdate(IScheduledJob job)
        {
            throw new NotSupportedException();
        }

        public bool AddOrUpdate(string jobName, IScheduledJob job)
        {
            throw new NotSupportedException();
        }

        public bool Remove(string jobName)
        {
            throw new NotSupportedException();
        }
    }
}
