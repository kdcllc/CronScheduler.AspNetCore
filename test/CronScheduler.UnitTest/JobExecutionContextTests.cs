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

public class JobExecutionContextTests
{
    [Fact]
    public async Task Cron_Run_Gets_Name_RunId_Trigger_And_Times()
    {
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(Instance(job));
        await h.StartAsync();

        h.Time.Advance(TimeSpan.FromSeconds(45));
        await UntilAsync(() => job.Runs == 1);

        var context = job.Contexts.Single();
        Assert.Equal(job.Name, context.JobName);
        Assert.NotEmpty(context.RunId);
        Assert.Equal(JobTrigger.Cron, context.Trigger);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 0, 1, 0, TimeSpan.Zero), context.ScheduledTime);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 0, 1, 15, TimeSpan.Zero), context.StartTime);
    }

    [Fact]
    public async Task Immediate_Then_Manual_Runs_Have_Their_Trigger_And_Distinct_RunIds()
    {
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(Instance(job, Cron("0 0 * * *", o => o.RunImmediately = true)));
        var start = h.Time.GetUtcNow();
        await h.StartAsync();
        await UntilAsync(() => job.Runs == 1);
        h.Time.Advance(TimeSpan.FromSeconds(5));

        await UntilAsync(() => h.Control.TriggerAsync(job.Name).GetAwaiter().GetResult(), "trigger accepted");
        await UntilAsync(() => job.Runs == 2);

        var contexts = job.Contexts.ToArray();
        Assert.Equal(JobTrigger.Immediate, contexts[0].Trigger);
        Assert.Equal(start, contexts[0].ScheduledTime);
        Assert.Equal(JobTrigger.Manual, contexts[1].Trigger);
        Assert.Equal(start.AddSeconds(5), contexts[1].ScheduledTime);
        Assert.Equal(start.AddSeconds(5), contexts[1].StartTime);
        Assert.NotEqual(contexts[0].RunId, contexts[1].RunId);
    }

    [Fact]
    public async Task Executing_The_AddJob_Proxy_Directly_Builds_A_Manual_Context_From_The_Clock()
    {
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(s => s.AddScheduler(b => b.AddJob(_ => job, Cron("0 0 * * *"), jobName: job.Name)));
        var proxy = h.Registration.Jobs[job.Name].ScheduledJob;
        h.Time.Advance(TimeSpan.FromMinutes(3));

        await proxy.ExecuteAsync(TestContext.Current.CancellationToken);

        Assert.NotSame(job, proxy);
        var context = job.Contexts.Single();
        Assert.Equal(job.Name, context.JobName);
        Assert.Equal(JobTrigger.Manual, context.Trigger);
        Assert.Equal(h.Time.GetUtcNow(), context.ScheduledTime);
        Assert.Equal(h.Time.GetUtcNow(), context.StartTime);
    }

    [Theory]
    [InlineData(null, "r", "jobName")]
    [InlineData("", "r", "jobName")]
    [InlineData("j", null, "runId")]
    [InlineData("j", "", "runId")]
    public void Constructor_Rejects_Missing_Name_Or_RunId(string? name, string? runId, string parameter)
    {
        using var services = new ServiceCollection().BuildServiceProvider();

        var error = Assert.ThrowsAny<ArgumentException>(
            () => new JobExecutionContext(name!, runId!, JobTrigger.Cron, default, default, services));

        Assert.Equal(parameter, error.ParamName);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Throwing_Job_Is_Logged_Reaches_The_Handler_And_Is_Not_Unobserved(bool withHandler)
    {
        var job = new ProbeJob { Throw = new InvalidOperationException("boom-" + Guid.NewGuid()) };
        var handled = new ConcurrentQueue<Exception>();
        var unobserved = new ConcurrentQueue<Exception>();
        EventHandler<UnobservedTaskExceptionEventArgs> watch = (_, e) =>
        {
            if (e.Exception.Flatten().InnerExceptions.Contains(job.Throw))
            {
                unobserved.Enqueue(e.Exception);
            }
        };
        TaskScheduler.UnobservedTaskException += watch;
        try
        {
            await using (var h = SchedulerHarness.Create(s =>
            {
                if (withHandler)
                {
                    // deliberately does not call SetObserved.
                    s.AddScheduler((_, e) => handled.Enqueue(e.Exception));
                }
                else
                {
                    s.AddScheduler();
                }

                s.AddSingleton<IScheduledJob>(job);
                s.Configure(job.Name, Cron());
            }))
            {
                await h.StartAsync();
                await h.AdvanceUntilAsync(() => h.Logs.Entries.Any(e => e.Level == LogLevel.Error && ReferenceEquals(e.Exception, job.Throw)), "the error log");
                if (withHandler)
                {
                    await UntilAsync(() => !handled.IsEmpty);
                    Assert.Same(job.Throw, ((AggregateException)handled.First()).InnerException);
                }

                await SettleAsync();
            }

            for (var i = 0; i < 3; i++)
            {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true);
                GC.WaitForPendingFinalizers();
            }

            Assert.Empty(unobserved);
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= watch;
        }
    }
}
