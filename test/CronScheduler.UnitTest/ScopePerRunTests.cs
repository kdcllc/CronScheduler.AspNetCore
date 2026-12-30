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

public class ScopePerRunTests
{
    private const string Yearly = "0 0 1 1 *";

    [Fact]
    public async Task Scoped_Dependency_Differs_Per_Run_By_Default()
    {
        var journal = new Journal();
        await using var h = Build(journal, b => b.AddJob<ScopedJob>(configure: Cron(Yearly)));

        await RunTwiceAsync(h, nameof(ScopedJob), () => journal.Jobs.Count);

        Assert.Equal(2, journal.Dependencies.Distinct().Count());
        Assert.Equal(2, journal.Jobs.Distinct().Count());
    }

    [Fact]
    public async Task UseScopePerRun_False_Through_Configure_Reuses_The_Same_Instances()
    {
        var journal = new Journal();
        await using var h = Build(journal, b => b.AddJob<ScopedJob, BoundOptions>(o =>
        {
            o.CronSchedule = Yearly;
            o.UseScopePerRun = false;
        }));

        await RunTwiceAsync(h, nameof(ScopedJob), () => journal.Jobs.Count);

        Assert.Single(journal.Dependencies.Distinct());
        Assert.Single(journal.Jobs.Distinct());
    }

    [Fact]
    public async Task Type_Registered_AsyncDisposable_Job_Is_Disposed_After_Each_Run()
    {
        var journal = new Journal();
        await using var h = Build(journal, b => b.AddJob<AsyncDisposableJob>(configure: Cron(Yearly)));

        await RunTwiceAsync(h, nameof(AsyncDisposableJob), () => journal.Disposed);

        // one for validation and one per run.
        Assert.Equal(3, journal.Disposed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Scoped_Factory_Job_Is_Disposed_After_Each_Run(bool asyncDisposable)
    {
        var journal = new Journal();
        await using var h = Build(journal, b => AddFactory(b, journal, asyncDisposable, scoped: true));
        var name = asyncDisposable ? nameof(AsyncDisposableJob) : nameof(DisposableJob);

        await RunTwiceAsync(h, name, () => journal.Disposed);

        // one for validation and one per run.
        Assert.Equal(3, journal.Disposed);
        Assert.Equal(2, journal.Jobs.Distinct().Count());
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task Unscoped_Factory_Job_Is_Disposed_Once_With_The_Provider(bool asyncDisposable, bool asyncProviderDispose)
    {
        var journal = new Journal();
        var h = Build(journal, b => AddFactory(b, journal, asyncDisposable, scoped: false));
        var name = asyncDisposable ? nameof(AsyncDisposableJob) : nameof(DisposableJob);

        await RunTwiceAsync(h, name, () => journal.Jobs.Count);

        Assert.Single(journal.Jobs.Distinct());
        Assert.Equal(0, journal.Disposed);
        await h.StopAsync(CancellationToken.None);

        if (asyncProviderDispose)
        {
            await h.Services.DisposeAsync();
        }
        else
        {
            h.Services.Dispose();
        }

        Assert.Equal(1, journal.Disposed);
    }

    [Fact]
    public async Task Instance_Registered_Job_Runs_Unscoped()
    {
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(Instance(job, Cron(Yearly)));

        await RunTwiceAsync(h, job.Name, () => job.Runs);

        // no scope per run: every run sees the same (root) provider.
        Assert.Single(job.Contexts.Select(c => c.Services).Distinct());
    }

    private static void AddFactory(SchedulerBuilder builder, Journal journal, bool asyncDisposable, bool scoped)
    {
        var options = Cron(Yearly, o => o.UseScopePerRun = scoped);

        if (asyncDisposable)
        {
            builder.AddJob(_ => new AsyncDisposableJob(journal), options);
        }
        else
        {
            builder.AddJob(_ => new DisposableJob(journal), options);
        }
    }

    private static SchedulerHarness Build(Journal journal, Action<SchedulerBuilder> add)
    {
        return SchedulerHarness.Create(s =>
        {
            s.AddSingleton(journal);
            s.AddScoped<Dependency>();
            s.AddScheduler(add);
        });
    }

    // startup validation builds (and disposes) a scoped job once, so completion is counted from the baseline.
    private static async Task RunTwiceAsync(SchedulerHarness h, string name, Func<int> completed)
    {
        await h.StartAsync();
        var baseline = completed();

        for (var run = 1; run <= 2; run++)
        {
            // Skip rejects the trigger while the previous run is still active.
            await UntilAsync(() => h.Control.TriggerAsync(name).GetAwaiter().GetResult(), "the trigger");
            var expected = baseline + run;
            await UntilAsync(() => completed() >= expected, "the run");
        }
    }
}
