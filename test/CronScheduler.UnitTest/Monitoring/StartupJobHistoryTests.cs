using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Monitoring;
using CronScheduler.Extensions.StartupInitializer;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

using Xunit;

namespace CronScheduler.UnitTest.Monitoring;

public class StartupJobHistoryTests
{
    [Fact]
    public async Task Records_Each_Job_In_Order_With_Outcome()
    {
        var time = new FakeTimeProvider();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(time);
        services.AddLogging();
        services.AddScheduler();
        services.AddStartupJobInitializer();
        services.AddSingleton<IStartupJob>(new GatedJob(gate.Task));
        services.AddSingleton<IStartupJob>(new FailingJob());
        await using var provider = services.BuildServiceProvider();
        var monitor = provider.GetRequiredService<ISchedulerMonitor>();
        Assert.Empty(monitor.GetStartupJobs());

        var run = provider.GetRequiredService<StartupJobInitializer>().StartJobsAsync(TestContext.Current.CancellationToken);

        var running = Assert.Single(monitor.GetStartupJobs());
        Assert.Equal(JobRunStatus.Running, running.Status);
        Assert.Null(running.Duration);
        time.Advance(TimeSpan.FromSeconds(3));
        gate.SetResult();
        await run;

        var records = monitor.GetStartupJobs();
        Assert.Equal(new[] { typeof(GatedJob).FullName, typeof(FailingJob).FullName }, records.Select(r => r.JobType));
        Assert.Equal(JobRunStatus.Succeeded, records[0].Status);
        Assert.Equal(TimeSpan.FromSeconds(3), records[0].Duration);
        Assert.Null(records[0].ErrorType);
        Assert.Equal(JobRunStatus.Failed, records[1].Status);
        Assert.Equal("System.InvalidOperationException", records[1].ErrorType);
        Assert.Equal("startup", records[1].ErrorMessage);
    }

    [Fact]
    public async Task Public_Constructor_Records_Nothing()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScheduler();
        services.AddStartupJobInitializer();
        await using var provider = services.BuildServiceProvider();

        await new StartupJobInitializer(new[] { new FailingJob() }, NullLoggerFactory.Instance)
            .StartJobsAsync(TestContext.Current.CancellationToken);

        Assert.Empty(provider.GetRequiredService<ISchedulerMonitor>().GetStartupJobs());
    }

    private sealed class GatedJob(Task gate) : IStartupJob
    {
        public Task ExecuteAsync(CancellationToken cancellationToken = default)
        {
            return gate;
        }
    }

    private sealed class FailingJob : IStartupJob
    {
        public Task ExecuteAsync(CancellationToken cancellationToken = default)
        {
            throw new InvalidOperationException("startup");
        }
    }
}
