using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Monitoring;
using CronScheduler.Extensions.Scheduler;
using CronScheduler.UnitTest.TestJobs;

using Microsoft.Extensions.DependencyInjection;

using Xunit;

using static CronScheduler.UnitTest.TestJobs.SchedulerHarness;

namespace CronScheduler.UnitTest.Monitoring;

public class SchedulerMonitorTests
{
    [Fact]
    public async Task Snapshot_Of_A_Paused_Job()
    {
        var job = new ProbeJob("b-job");
        var other = new ProbeJob("a-job");
        await using var h = SchedulerHarness.Create(s =>
        {
            Instance(job, Cron(EveryMinute, o => o.UseScopePerRun = false))(s);
            s.AddSingleton<IScheduledJob>(other);
            s.Configure(other.Name, Cron());
        });
        var monitor = h.Services.GetRequiredService<ISchedulerMonitor>();
        Assert.True(h.Control.Pause(job.Name));

        Assert.Equal(new[] { "a-job", "b-job" }, monitor.GetJobs().Select(j => j.Name));
        var snapshot = monitor.GetJob(job.Name)!;

        Assert.Equal(typeof(ProbeJob).FullName, snapshot.JobType);
        Assert.Equal(EveryMinute, snapshot.CronSchedule);
        Assert.Equal(TimeZoneInfo.FindSystemTimeZoneById("UTC").Id, snapshot.CronTimeZone);
        Assert.Equal(OverlapPolicy.Skip, snapshot.OverlapPolicy);
        Assert.False(snapshot.RunImmediately);
        Assert.False(snapshot.UseScopePerRun);
        Assert.True(snapshot.IsPaused);
        Assert.False(snapshot.IsRunning);
        Assert.Equal(0, snapshot.ActiveRunCount);
        Assert.False(snapshot.HasPendingRun);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 0, 1, 0, TimeSpan.Zero), snapshot.NextRunTime);
        Assert.Null(snapshot.LastRunTime);
        Assert.Null(snapshot.LastRun);
        Assert.False(snapshot.ScheduleOverridden);
        Assert.Null(monitor.GetJob("nope"));
        Assert.Empty(monitor.GetRuns("nope"));
    }

    [Fact]
    public async Task Snapshot_Of_A_Running_Job_With_A_Pending_Run()
    {
        var job = new ProbeJob();
        job.Block();
        await using var h = SchedulerHarness.Create(
            Instance(job, Cron(EveryMinute, o =>
            {
                o.OverlapPolicy = OverlapPolicy.QueueOne;
                o.RunImmediately = true;
            })));
        var monitor = h.Services.GetRequiredService<ISchedulerMonitor>();
        await h.StartAsync();
        await UntilAsync(() => job.Runs == 1);
        Assert.True(await h.Control.TriggerAsync(job.Name, TestContext.Current.CancellationToken));

        var snapshot = monitor.GetJob(job.Name)!;
        Assert.True(snapshot.IsRunning);
        Assert.Equal(1, snapshot.ActiveRunCount);
        Assert.True(snapshot.HasPendingRun);
        Assert.True(snapshot.RunImmediately);
        Assert.True(snapshot.UseScopePerRun);
        Assert.Equal(OverlapPolicy.QueueOne, snapshot.OverlapPolicy);
        Assert.Null(snapshot.LastRun);
        Assert.Equal(JobTrigger.Immediate, Assert.Single(monitor.GetRuns(job.Name)).Trigger);

        job.Release();
        await UntilAsync(() => monitor.GetJob(job.Name)!.TotalRuns == 2);

        snapshot = monitor.GetJob(job.Name)!;
        Assert.Equal(JobTrigger.Manual, snapshot.LastRun!.Trigger);
        Assert.Equal(snapshot.LastRun.StartTime, snapshot.LastRunTime);
        Assert.False(snapshot.HasPendingRun);
    }

    [Fact]
    public async Task Jobs_That_Could_Not_Be_Scheduled_And_AddJob_Jobs_Are_Listed()
    {
        await using var h = SchedulerHarness.Create(s =>
        {
            s.AddSingleton<Journal>();
            s.AddSingleton<Dependency>();
            s.AddScheduler(b =>
            {
                b.AddJob<ScopedJob>(configure: Cron("0 0 30 2 *"));
                return;
            });
        });

        var snapshot = Assert.Single(h.Services.GetRequiredService<ISchedulerMonitor>().GetJobs());

        Assert.Equal(typeof(ScopedJob).FullName, snapshot.JobType);
        Assert.Equal("0 0 30 2 *", snapshot.CronSchedule);
        Assert.Null(snapshot.NextRunTime);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Job_Type_Of_An_Interface_Factory_Is_The_Runtime_Type_After_The_First_Run(bool scoped)
    {
        await using var h = SchedulerHarness.Create(s =>
        {
            s.AddSingleton<Journal>();
            s.AddSingleton<Dependency>();
            s.AddScheduler(b =>
            {
                b.AddJob<IPlugin>(_ => new Plugin(), Cron("0 0 1 1 *", o => o.UseScopePerRun = scoped), jobName: "Plugin");
                b.AddJob<ScopedJob>(configure: Cron("0 0 1 1 *"));
                return;
            });
        });
        await h.StartAsync();
        var monitor = h.Services.GetRequiredService<ISchedulerMonitor>();

        // startup validation built an instance, but nothing ran yet.
        Assert.Equal(typeof(IPlugin).FullName, monitor.GetJob("Plugin")!.JobType);
        Assert.Equal(typeof(ScopedJob).FullName, monitor.GetJob("ScopedJob")!.JobType);

        Assert.True(await h.Control.TriggerAsync("Plugin", TestContext.Current.CancellationToken));
        await UntilAsync(() => monitor.GetJob("Plugin")!.TotalRuns == 1, "the run");

        Assert.Equal(typeof(Plugin).FullName, monitor.GetJob("Plugin")!.JobType);
    }

    [Fact]
    public async Task Next_Occurrences()
    {
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(Instance(job));
        var monitor = h.Services.GetRequiredService<ISchedulerMonitor>();
        Assert.NotNull(h.Registration);
        h.Time.Advance(TimeSpan.FromMinutes(10));

        var next = monitor.GetNextOccurrences(job.Name, 100);

        Assert.Equal(100, next.Count);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 0, 11, 0, TimeSpan.Zero), next[0]);
        Assert.Equal(next[0].AddMinutes(1), next[1]);
        Assert.Single(monitor.GetNextOccurrences(job.Name, 1));
        Assert.Empty(monitor.GetNextOccurrences("nope", 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => monitor.GetNextOccurrences(job.Name, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => monitor.GetNextOccurrences(job.Name, 101));
    }

    public interface IPlugin : IScheduledJob
    {
    }

    private sealed class Plugin : IPlugin
    {
        public string Name => nameof(Plugin);

        public Task ExecuteAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }
    }
}
