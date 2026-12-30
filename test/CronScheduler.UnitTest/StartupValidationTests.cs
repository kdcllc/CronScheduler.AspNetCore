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

public class StartupValidationTests
{
    private const string Yearly = "0 0 1 1 *";

    [Theory]
    [InlineData(EveryMinute, "Not/AZone", "unknown CronTimeZone 'Not/AZone'")]
    [InlineData("H * * * *", "UTC", "is invalid")]
    [InlineData("0 0 30 2 *", "UTC", "no future occurrence")]
    [InlineData("", "UTC", "CronSchedule is empty")]
    public async Task Bad_Schedule_Fails_The_Start(string cron, string zone, string expected)
    {
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(Instance(job, o =>
        {
            o.CronSchedule = cron;
            o.CronTimeZone = zone;
        }));

        var error = await Assert.ThrowsAsync<OptionsValidationException>(h.StartAsync);

        var failure = Assert.Single(error.Failures);
        Assert.Contains(job.Name, failure);
        Assert.Contains(expected, failure);
    }

    [Fact]
    public async Task Name_Mismatch_Unbuildable_Job_And_Bad_Schedule_Are_Aggregated()
    {
        await using var h = SchedulerHarness.Create(s => s.AddScheduler(b =>
        {
            b.AddJob(_ => new ArgumentJob("actual", new()), Cron(), jobName: "registered");
            b.AddJob<ProbeJob>(_ => throw new InvalidOperationException("no ctor"), Cron(), jobName: "broken");
            b.AddJob(_ => new ArgumentJob("late", new()), Cron("0 0 30 2 *"), jobName: "late");
        }));

        var error = await Assert.ThrowsAsync<OptionsValidationException>(h.StartAsync);

        Assert.Contains(error.Failures, f => f.Contains("'registered'") && f.Contains("'actual' differs"));
        Assert.Contains(error.Failures, f => f.Contains("'broken' cannot be constructed: no ctor"));
        Assert.Contains(error.Failures, f => f.Contains("'late'") && f.Contains("no future occurrence"));
    }

    [Fact]
    public async Task Custom_Registration_Is_Checked_For_Name_Mismatch()
    {
        var wrapper = new SchedulerTaskWrapper(Cronos.CronExpression.Parse(EveryMinute), new ProbeJob("actual"), DateTimeOffset.MaxValue, TimeZoneInfo.Utc);
        var registration = new Moq.Mock<ISchedulerRegistration>();
        registration.SetupGet(r => r.Jobs).Returns(new Dictionary<string, SchedulerTaskWrapper> { ["key"] = wrapper });
        await using var h = SchedulerHarness.Create(s =>
        {
            s.AddSingleton(registration.Object);
            s.AddScheduler();
        });

        var error = await Assert.ThrowsAsync<OptionsValidationException>(h.StartAsync);

        Assert.Contains("'actual' differs", Assert.Single(error.Failures));
    }

    [Fact]
    public async Task ValidateOnStart_False_Starts_And_Skips_The_Impossible_Job_With_An_Error()
    {
        var job = new ProbeJob();
        await using var h = SchedulerHarness.Create(s =>
        {
            s.AddScheduler(b => b.ValidateOnStart(false));
            s.AddSingleton<IScheduledJob>(job);
            s.Configure(job.Name, Cron("0 0 30 2 *"));
        });

        await h.StartAsync();

        Assert.False(h.Registration.Jobs.ContainsKey(job.Name));
        Assert.Contains(h.Logs.Entries, e => e.Level == LogLevel.Error && e.Message.Contains(job.Name));
    }

    [Fact]
    public async Task Concurrent_Host_Start_Fails_Before_Any_Service_Starts()
    {
        var job = new ProbeJob();
        var probe = new ProbeService();
        using var host = new HostBuilder()
            .ConfigureServices(s =>
            {
                s.Configure<HostOptions>(o => o.ServicesStartConcurrently = true);
                Instance(job, Cron(Yearly, o => o.RunImmediately = true))(s);
                s.AddScheduler(b => b.AddJob<ProbeJob>(
                    _ =>
                    {
                        Thread.Sleep(200);
                        throw new InvalidOperationException("no ctor");
                    },
                    Cron(),
                    jobName: "broken"));
                s.AddSingleton<IHostedService>(probe);
            })
            .Build();

        await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));
        await Task.Delay(500, TestContext.Current.CancellationToken);

        Assert.False(probe.Started);
        Assert.Equal(0, job.Runs);
    }

    [Fact]
    public async Task Concurrent_Host_Start_Validates_Once()
    {
        var made = 0;
        using var host = new HostBuilder()
            .ConfigureServices(s =>
            {
                s.Configure<HostOptions>(o => o.ServicesStartConcurrently = true);
                s.AddScheduler(b => b.AddJob(
                    _ =>
                    {
                        Interlocked.Increment(ref made);
                        return new ProbeJob("once");
                    },
                    Cron(Yearly),
                    jobName: "once"));
            })
            .Build();

        await host.StartAsync(TestContext.Current.CancellationToken);
        await host.StopAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, made);
    }

    [Fact]
    public async Task Sequential_Host_Validates_After_Earlier_Services_Started()
    {
        var probe = new ProbeService();
        var startedBeforeValidation = new List<bool>();
        using var host = new HostBuilder()
            .ConfigureServices(s =>
            {
                s.AddSingleton<IHostedService>(probe);
                s.AddScheduler(b => b.AddJob(
                    _ =>
                    {
                        startedBeforeValidation.Add(probe.Started);
                        return new ProbeJob("ordered");
                    },
                    Cron(Yearly),
                    jobName: "ordered"));
            })
            .Build();

        await host.StartAsync(TestContext.Current.CancellationToken);
        await host.StopAsync(TestContext.Current.CancellationToken);

        Assert.True(Assert.Single(startedBeforeValidation));
    }

    [Fact]
    public async Task Alias_Of_An_Unbuildable_Job_Is_Reported_Once()
    {
        await using var h = SchedulerHarness.Create(s =>
        {
            s.AddScheduler(b => b.AddJob<ProbeJob>(
                _ => throw new InvalidOperationException("no ctor"),
                Cron(),
                jobName: "broken"));
            s.Configure("alias", Cron());
        });
        var registration = (SchedulerRegistration)h.Registration;
        registration.AddOrUpdate("alias", registration.RegisteredJobs["broken"]);

        var error = await Assert.ThrowsAsync<OptionsValidationException>(h.StartAsync);

        Assert.Single(error.Failures, f => f.Contains("cannot be constructed"));
        Assert.Contains(error.Failures, f => f.Contains("'alias'") && f.Contains("differs"));
    }

    [Fact]
    public async Task An_Unscoped_Alias_Builds_Only_The_Instance_Its_Runs_Use()
    {
        var made = 0;
        var used = new ConcurrentQueue<CountedJob>();
        var disposed = new ConcurrentQueue<CountedJob>();
        var h = SchedulerHarness.Create(s =>
        {
            s.AddScheduler(b => b.AddJob(
                _ =>
                {
                    Interlocked.Increment(ref made);
                    return new CountedJob(used, disposed);
                },
                Cron(Yearly),
                jobName: CountedJob.JobName));
            s.Configure("alias", Cron(Yearly, o => o.UseScopePerRun = false));
        });
        var registration = (SchedulerRegistration)h.Registration;
        registration.AddOrUpdate("alias", registration.RegisteredJobs[CountedJob.JobName]);

        // an alias differs from the job's name, which validation reports after it built the job.
        var error = await Assert.ThrowsAsync<OptionsValidationException>(h.StartAsync);
        Assert.Contains("'alias'", Assert.Single(error.Failures));

        var job = registration.Jobs["alias"].ScheduledJob;
        await job.ExecuteAsync(TestContext.Current.CancellationToken);
        await job.ExecuteAsync(TestContext.Current.CancellationToken);
        await h.DisposeAsync();

        Assert.Equal(1, made);
        var instance = Assert.Single(used.Distinct());
        Assert.Same(instance, Assert.Single(disposed));
    }

    private sealed class CountedJob(ConcurrentQueue<CountedJob> used, ConcurrentQueue<CountedJob> disposed) : IScheduledJob, IDisposable
    {
        public const string JobName = "cached";

        public string Name => JobName;

        public Task ExecuteAsync(CancellationToken cancellationToken)
        {
            used.Enqueue(this);
            return Task.CompletedTask;
        }

        public void Dispose()
        {
            disposed.Enqueue(this);
        }
    }

    private sealed class ProbeService : IHostedService
    {
        public bool Started { get; private set; }

        public Task StartAsync(CancellationToken cancellationToken)
        {
            Started = true;
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }
    }
}
