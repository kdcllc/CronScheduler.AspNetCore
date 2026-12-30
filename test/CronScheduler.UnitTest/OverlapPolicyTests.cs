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

public class OverlapPolicyTests
{
    [Fact]
    public void Defaults_Are_Skip_And_Scope_Per_Run()
    {
        var options = new SchedulerOptions();

        Assert.Equal(OverlapPolicy.Skip, options.OverlapPolicy);
        Assert.True(options.UseScopePerRun);
    }

    [Fact]
    public async Task Skip_Keeps_One_Run_Of_A_Slow_Job_Across_Cron_Occurrences()
    {
        var job = new ProbeJob();
        job.Block();
        await using var h = SchedulerHarness.Create(Instance(job));
        await h.StartAsync();

        await h.AdvanceUntilAsync(() => job.Runs == 1);
        await h.AdvanceUntilAsync(() => h.Logs.Entries.Any(e => e.Message.Contains("is skipped")), "a skip");

        Assert.False(await h.Control.TriggerAsync(job.Name, TestContext.Current.CancellationToken));
        Assert.Equal(1, job.Runs);
        Assert.Equal(1, job.MaxConcurrent);
        job.Release();
    }

    [Fact]
    public async Task Allow_Runs_The_Job_Concurrently()
    {
        var job = new ProbeJob();
        job.Block();
        await using var h = SchedulerHarness.Create(Instance(job, Cron("0 0 * * *", o => o.OverlapPolicy = OverlapPolicy.Allow)));
        await h.StartAsync();

        Assert.True(await h.Control.TriggerAsync(job.Name, TestContext.Current.CancellationToken));
        Assert.True(await h.Control.TriggerAsync(job.Name, TestContext.Current.CancellationToken));

        await UntilAsync(() => job.Active == 2, "two concurrent runs");
        job.Release();
    }

    [Fact]
    public async Task QueueOne_Defers_Exactly_One_Run_Until_The_Active_Run_Ends()
    {
        var job = new ProbeJob();
        job.Block();
        await using var h = SchedulerHarness.Create(Instance(job, Cron("0 0 * * *", o => o.OverlapPolicy = OverlapPolicy.QueueOne)));
        await h.StartAsync();
        var token = TestContext.Current.CancellationToken;

        Assert.True(await h.Control.TriggerAsync(job.Name, token));
        await UntilAsync(() => job.Runs == 1);
        Assert.True(await h.Control.TriggerAsync(job.Name, token));
        Assert.False(await h.Control.TriggerAsync(job.Name, token));
        await SettleAsync();
        Assert.Equal(1, job.Runs);

        job.Release();

        await UntilAsync(() => job.Runs == 2 && job.Active == 0, "the deferred run");
        await SettleAsync();
        Assert.Equal(2, job.Runs);
        Assert.Equal(1, job.MaxConcurrent);
    }

    [Fact]
    public async Task Configure_Delegate_On_Typed_Options_Can_Allow_Overlap()
    {
        var job = new ProbeJob();
        job.Block();
        await using var h = SchedulerHarness.Create(s => s.AddScheduler(b => b.AddJob<ProbeJob, BoundOptions>(
            _ => job,
            o =>
            {
                o.CronSchedule = "0 0 * * *";
                o.OverlapPolicy = OverlapPolicy.Allow;
            },
            jobName: job.Name)));
        await h.StartAsync();

        await h.Control.TriggerAsync(job.Name, TestContext.Current.CancellationToken);
        await h.Control.TriggerAsync(job.Name, TestContext.Current.CancellationToken);

        await UntilAsync(() => job.Active == 2, "two concurrent runs");
        job.Release();
    }
}
