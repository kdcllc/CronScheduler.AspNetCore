using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Monitoring;
using CronScheduler.Extensions.Scheduler;
using CronScheduler.UnitTest.TestJobs;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Xunit;

using static CronScheduler.UnitTest.TestJobs.SchedulerHarness;

namespace CronScheduler.UnitTest.Monitoring;

public class RunHistoryTests
{
    private const string Yearly = "0 0 1 1 *";

    [Fact]
    public async Task Success_Records_Times_Duration_And_Status()
    {
        var job = new ProbeJob();
        job.Block();
        await using var h = await StartAsync(job);
        var monitor = Monitor(h);
        var started = h.Time.GetUtcNow();

        await TriggerAsync(h, job);
        await UntilAsync(() => job.Runs == 1);

        var running = Assert.Single(monitor.GetRuns(job.Name));
        Assert.Equal(JobRunStatus.Running, running.Status);
        Assert.Equal(job.Contexts.Single().RunId, running.RunId);
        Assert.Equal(job.Name, running.JobName);
        Assert.Equal(JobTrigger.Manual, running.Trigger);
        Assert.Equal(started, running.ScheduledTime);
        Assert.Equal(started, running.StartTime);
        Assert.Null(running.EndTime);
        Assert.Null(running.Duration);

        h.Time.Advance(TimeSpan.FromSeconds(7));
        job.Release();
        var done = await CompletedAsync(monitor, job.Name, 1);

        Assert.Equal(JobRunStatus.Succeeded, done.Status);
        Assert.Equal(TimeSpan.FromSeconds(7), done.Duration);
        Assert.Equal(started.AddSeconds(7), done.EndTime);
        Assert.Null(done.ErrorType);

        // a returned record is a copy.
        Assert.Equal(JobRunStatus.Running, running.Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Failure_Records_Error_Fields(bool capture)
    {
        var job = new ProbeJob { Throw = new InvalidOperationException(new string('x', 1000)) };
        await using var h = await StartAsync(job, o =>
        {
            o.CaptureExceptionDetails = capture;
            o.MaxErrorDetailLength = 256;
        });

        await TriggerAsync(h, job);
        var run = await CompletedAsync(Monitor(h), job.Name, 1);

        Assert.Equal(JobRunStatus.Failed, run.Status);
        Assert.Equal("System.InvalidOperationException", run.ErrorType);
        Assert.Equal(new string('x', 1000), run.ErrorMessage);

        if (capture)
        {
            Assert.Equal(256, run.ErrorDetail!.Length);
            Assert.StartsWith("System.InvalidOperationException: xxx", run.ErrorDetail);
        }
        else
        {
            Assert.Null(run.ErrorDetail);
        }
    }

    [Fact]
    public async Task Cancellation_By_Stopping_Is_Canceled_And_Not_A_Failure()
    {
        var job = new TokenJob { Throw = new InvalidOperationException("boom") };
        await using var h = await StartAsync(job);
        var monitor = Monitor(h);

        await TriggerAsync(h, job);
        await CompletedAsync(monitor, job.Name, 1);

        job.Throw = null;
        await TriggerAsync(h, job);
        await UntilAsync(() => job.Runs == 2);
        await h.StopAsync(TestContext.Current.CancellationToken);
        var run = await CompletedAsync(monitor, job.Name, 2);

        Assert.Equal(JobRunStatus.Canceled, run.Status);
        Assert.Null(run.ErrorType);
        var snapshot = monitor.GetJob(job.Name)!;
        Assert.Equal(2, snapshot.TotalRuns);
        Assert.Equal(1, snapshot.TotalFailures);
        Assert.Equal(1, snapshot.ConsecutiveFailures);
    }

    [Fact]
    public async Task OperationCanceled_Without_Stopping_Is_Failed()
    {
        var job = new ProbeJob { Throw = new OperationCanceledException() };
        await using var h = await StartAsync(job);

        await TriggerAsync(h, job);
        var run = await CompletedAsync(Monitor(h), job.Name, 1);

        Assert.Equal(JobRunStatus.Failed, run.Status);
        Assert.Equal("System.OperationCanceledException", run.ErrorType);
    }

    [Fact]
    public async Task History_Is_Bounded_Newest_First_And_Counters_Accumulate()
    {
        var job = new ProbeJob();
        await using var h = await StartAsync(job, o => o.HistorySize = 2);
        var monitor = Monitor(h);

        async Task RunAsync(Exception? error, int total)
        {
            job.Throw = error;
            await TriggerAsync(h, job);
            await UntilAsync(() => monitor.GetJob(job.Name)!.TotalRuns == total && !monitor.GetJob(job.Name)!.IsRunning);
        }

        await RunAsync(new InvalidOperationException(), 1);
        await RunAsync(new InvalidOperationException(), 2);
        Assert.Equal(2, monitor.GetJob(job.Name)!.ConsecutiveFailures);
        await RunAsync(null, 3);

        var snapshot = monitor.GetJob(job.Name)!;
        Assert.Equal(0, snapshot.ConsecutiveFailures);
        Assert.Equal(2, snapshot.TotalFailures);

        var runs = monitor.GetRuns(job.Name);
        var ids = job.Contexts.Select(c => c.RunId).ToArray();
        Assert.Equal(new[] { ids[2], ids[1] }, runs.Select(r => r.RunId));
        Assert.Equal(ids[2], snapshot.LastRun!.RunId);
    }

    [Fact]
    public async Task Concurrent_Runs_Are_Recorded_Separately_And_Eviction_Keeps_Last_Completed()
    {
        var job = new ProbeJob();
        await using var h = await StartAsync(job, o => o.HistorySize = 1, o => o.OverlapPolicy = OverlapPolicy.Allow);
        var monitor = Monitor(h);
        await TriggerAsync(h, job);
        var first = await CompletedAsync(monitor, job.Name, 1);

        job.Block();
        await TriggerAsync(h, job);
        await TriggerAsync(h, job);
        await UntilAsync(() => job.Runs == 3);

        Assert.Equal(JobRunStatus.Running, Assert.Single(monitor.GetRuns(job.Name)).Status);
        Assert.Equal(2, monitor.GetJob(job.Name)!.ActiveRunCount);
        Assert.Equal(first.RunId, monitor.GetJob(job.Name)!.LastRun!.RunId);

        // the evicted running record is still counted.
        job.Release();
        await UntilAsync(() => monitor.GetJob(job.Name)!.TotalRuns == 3);
    }

    [Fact]
    public async Task History_Survives_Reload_And_Is_Dropped_On_Remove()
    {
        var job = new ProbeJob();
        await using var h = await StartAsync(job);
        var monitor = Monitor(h);
        await TriggerAsync(h, job);
        await CompletedAsync(monitor, job.Name, 1);

        Assert.True(h.Registration.AddOrUpdate(job.Name, job, new SchedulerOptions { CronSchedule = Yearly }));
        Assert.Single(monitor.GetRuns(job.Name));
        Assert.Equal(1, monitor.GetJob(job.Name)!.TotalRuns);

        Assert.True(h.Registration.Remove(job.Name));
        Assert.Empty(monitor.GetRuns(job.Name));
        Assert.Null(monitor.GetJob(job.Name));

        Assert.True(h.Registration.AddOrUpdate(job.Name, job, new SchedulerOptions { CronSchedule = Yearly }));
        Assert.Equal(0, monitor.GetJob(job.Name)!.TotalRuns);
    }

    [Theory]
    [InlineData(1, 256, true)]
    [InlineData(1000, 65536, true)]
    [InlineData(0, 256, false)]
    [InlineData(1001, 256, false)]
    [InlineData(1, 255, false)]
    [InlineData(1, 65537, false)]
    public async Task Options_Are_Validated_When_The_Monitor_Is_Resolved(int historySize, int detailLength, bool valid)
    {
        await using var h = SchedulerHarness.Create(s =>
        {
            s.AddScheduler();
            s.AddScheduler();
            s.Configure<SchedulerMonitorOptions>(o =>
            {
                o.HistorySize = historySize;
                o.MaxErrorDetailLength = detailLength;
            });
        });

        if (valid)
        {
            Assert.NotNull(Monitor(h));
        }
        else
        {
            Assert.Single(Assert.Throws<OptionsValidationException>(() => Monitor(h)).Failures);
        }
    }

    private static ISchedulerMonitor Monitor(SchedulerHarness h)
    {
        return h.Services.GetRequiredService<ISchedulerMonitor>();
    }

    private static async Task<SchedulerHarness> StartAsync(
        IScheduledJob job,
        Action<SchedulerMonitorOptions>? monitor = null,
        Action<SchedulerOptions>? options = null)
    {
        var h = SchedulerHarness.Create(s =>
        {
            Instance(job, Cron(Yearly, options))(s);
            s.Configure<SchedulerMonitorOptions>(o => monitor?.Invoke(o));
        });
        await h.StartAsync();

        return h;
    }

    private static async Task TriggerAsync(SchedulerHarness h, IScheduledJob job)
    {
        Assert.True(await h.Control.TriggerAsync(job.Name, TestContext.Current.CancellationToken));
    }

    // waits until the run count is reached and the newest run has ended.
    private static async Task<JobRunRecord> CompletedAsync(ISchedulerMonitor monitor, string name, int total)
    {
        await UntilAsync(
            () => monitor.GetJob(name)!.TotalRuns == total && !monitor.GetJob(name)!.IsRunning,
            "the run to complete");

        return monitor.GetRuns(name)[0];
    }

    [Fact]
    public async Task A_Run_Cancelled_By_Shutdown_Is_Not_Reported_As_A_Failure()
    {
        var job = new TokenJob();
        var unhandled = 0;
        await using var h = SchedulerHarness.Create(s =>
        {
            s.AddScheduler((_, args) =>
            {
                Interlocked.Increment(ref unhandled);
                args.SetObserved();
            });
            s.AddSingleton<IScheduledJob>(job);
            s.Configure(job.Name, Cron(Yearly));
        });
        await h.StartAsync();
        await TriggerAsync(h, job);
        await UntilAsync(() => job.Runs == 1, "the run");

        await h.StopAsync(TestContext.Current.CancellationToken);

        var entry = Assert.Single(h.Logs.Entries, e => e.Message.Contains("run was cancelled"));
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.DoesNotContain(h.Logs.Entries, e => e.Message.Contains("unhandled exception"));
        Assert.DoesNotContain(h.Logs.Entries, e => e.Level >= LogLevel.Error);
        Assert.Equal(0, Volatile.Read(ref unhandled));
        var record = Assert.Single(h.Services.GetRequiredService<ISchedulerMonitor>().GetRuns(job.Name));
        Assert.Equal(JobRunStatus.Canceled, record.Status);
    }

    private sealed class TokenJob : IScheduledJob
    {
        private int _runs;

        public string Name => nameof(TokenJob);

        public Exception? Throw { get; set; }

        public int Runs => Volatile.Read(ref _runs);

        public Task ExecuteAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _runs);

            return Throw != null ? Task.FromException(Throw) : Task.Delay(Timeout.Infinite, cancellationToken);
        }
    }
}
