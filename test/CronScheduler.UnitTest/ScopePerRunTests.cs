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

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task Unscoped_Factory_Instances_Built_By_Validation_Are_Disposed_With_The_Provider(bool asyncDisposable, bool run)
    {
        var journal = new Journal();
        var made = 0;
        var h = Build(journal, b =>
        {
            var options = Cron(Yearly, o => o.UseScopePerRun = false);

            if (asyncDisposable)
            {
                b.AddJob(
                    _ =>
                    {
                        Interlocked.Increment(ref made);
                        return new AsyncDisposableJob(journal);
                    },
                    options);
            }
            else
            {
                b.AddJob(
                    _ =>
                    {
                        Interlocked.Increment(ref made);
                        return new DisposableJob(journal);
                    },
                    options);
            }
        });
        var name = asyncDisposable ? nameof(AsyncDisposableJob) : nameof(DisposableJob);

        if (run)
        {
            await RunTwiceAsync(h, name, () => journal.Jobs.Count);
        }
        else
        {
            await h.StartAsync();
        }

        await h.StopAsync(CancellationToken.None);
        await h.Services.DisposeAsync();

        // validation builds the instance the runs use.
        Assert.Equal(1, made);
        Assert.Equal(1, journal.Disposed);
    }

    [Fact]
    public async Task Unscoped_Factory_Job_Is_Disposed_Before_Its_Transient_Dependency()
    {
        var journal = new Journal();
        var alive = new ConcurrentQueue<bool>();
        var h = SchedulerHarness.Create(s =>
        {
            s.AddTransient<Writer>();
            s.AddScheduler(b => b.AddJob(
                sp => new WriterJob(sp.GetRequiredService<Writer>(), alive),
                Cron(Yearly, o => o.UseScopePerRun = false)));
        });
        await h.StartAsync();

        Assert.True(await h.Control.TriggerAsync(nameof(WriterJob), TestContext.Current.CancellationToken));
        await h.StopAsync(CancellationToken.None);
        await h.Services.DisposeAsync();

        Assert.True(Assert.Single(alive));
    }

    private sealed class Writer : IDisposable
    {
        public bool Disposed { get; private set; }

        public void Dispose()
        {
            Disposed = true;
        }
    }

    private sealed class WriterJob(Writer writer, ConcurrentQueue<bool> alive) : IScheduledJob, IDisposable
    {
        public string Name => nameof(WriterJob);

        public Task ExecuteAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public void Dispose()
        {
            alive.Enqueue(!writer.Disposed);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_Dispose_Error_Does_Not_Replace_The_Job_Exception(bool factory)
    {
        var jobError = new InvalidOperationException("job failed");
        var reported = new ConcurrentQueue<Exception>();
        await using var h = SchedulerHarness.Create(s =>
        {
            s.AddSingleton(new ThrowingDisposeJob.Error(jobError));
            s.AddScheduler(b =>
            {
                b.AddUnobservedTaskExceptionHandler(_ => (_, e) =>
                {
                    reported.Enqueue(e.Exception);
                    e.SetObserved();
                });

                if (factory)
                {
                    b.AddJob(sp => new ThrowingDisposeJob(sp.GetRequiredService<ThrowingDisposeJob.Error>()), Cron(Yearly));
                }
                else
                {
                    b.AddJob<ThrowingDisposeJob>(configure: Cron(Yearly));
                }
            });
        });
        await h.StartAsync();
        var validationLogs = DisposeLogs(h);

        Assert.True(await h.Control.TriggerAsync(nameof(ThrowingDisposeJob), TestContext.Current.CancellationToken));
        await UntilAsync(() => !reported.IsEmpty, "the handler");

        Assert.Same(jobError, Assert.Single(reported).GetBaseException());
        Assert.Contains(h.Logs.Entries, e => e.Level == LogLevel.Error && ReferenceEquals(e.Exception?.GetBaseException(), jobError));
        Assert.True(DisposeLogs(h) > validationLogs);
    }

    private static int DisposeLogs(SchedulerHarness h)
    {
        return h.Logs.Entries.Count(e => e.Exception?.Message == "dispose failed");
    }

    private sealed class ThrowingDisposeJob(ThrowingDisposeJob.Error error) : IScheduledJob, IDisposable
    {
        public string Name => nameof(ThrowingDisposeJob);

        public Task ExecuteAsync(CancellationToken cancellationToken)
        {
            return Task.FromException(error.Exception);
        }

        public void Dispose()
        {
            throw new InvalidOperationException("dispose failed");
        }

        public sealed record Error(Exception Exception);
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
