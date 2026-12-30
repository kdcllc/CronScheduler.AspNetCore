using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.StartupInitializer;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using Moq;

using Xunit;

namespace CronScheduler.UnitTest;

public class StartupJobInitializerTests
{
    [Fact]
    public async Task StartJobsAsync_Runs_All_Jobs_In_Order_And_Logs_Completion()
    {
        var order = new List<string>();
        var (sut, logger) = Create(new RecordingJob(order, "first"), new RecordingJob(order, "second"));

        await sut.StartJobsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new[] { "first", "second" }, order);
        var logs = SchedulerCoverageTests.Logs(logger);
        Assert.Contains(logs, l => l.Level == LogLevel.Information && l.Message.Contains("start queuing 2 jobs"));
        Assert.Contains(logs, l => l.Level == LogLevel.Information && l.Message.Contains("completed queuing 2 jobs"));
        Assert.Equal(2, logs.Count(l => l.Level == LogLevel.Information && l.Message.EndsWith("RecordingJob completed")));
        Assert.DoesNotContain(logs, l => l.Level == LogLevel.Error);
    }

    [Fact]
    public async Task StartJobsAsync_With_No_Jobs_Logs_Zero_Count()
    {
        var (sut, logger) = Create();

        await sut.StartJobsAsync(TestContext.Current.CancellationToken);

        Assert.Contains(SchedulerCoverageTests.Logs(logger), l => l.Message.Contains("completed queuing 0 jobs"));
    }

    [Fact]
    public async Task StartJobsAsync_Failing_Job_Is_Logged_And_Following_Job_Still_Runs()
    {
        var order = new List<string>();
        var (sut, logger) = Create(
            new RecordingJob(order, "bad", new InvalidOperationException("kaboom")),
            new RecordingJob(order, "good"));

        await sut.StartJobsAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new[] { "bad", "good" }, order);
        var logs = SchedulerCoverageTests.Logs(logger);
        var error = Assert.Single(logs, l => l.Level == LogLevel.Error);
        Assert.Contains("kaboom", error.Message);
        Assert.Contains(logs, l => l.Message.Contains("completed queuing 2 jobs"));
    }

    [Fact]
    public async Task StartJobsAsync_Cancelled_Token_Rethrows_And_Logs_Initialization_Failure()
    {
        var order = new List<string>();
        var (sut, logger) = Create(new RecordingJob(order, "never"));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sut.StartJobsAsync(cts.Token));

        Assert.Empty(order);
        var logs = SchedulerCoverageTests.Logs(logger);
        var error = Assert.Single(logs, l => l.Level == LogLevel.Error);
        Assert.Contains("initialization failed", error.Message);
        Assert.DoesNotContain(logs, l => l.Message.Contains("completed queuing"));
    }

    [Fact]
    public async Task StartJobsAsync_Does_Not_Capture_The_Synchronization_Context()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (sut, logger) = Create(new PendingJob(release.Task));
        var context = new CountingSynchronizationContext();
        var original = SynchronizationContext.Current;
        Task running;

        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            running = sut.StartJobsAsync(TestContext.Current.CancellationToken);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(original);
        }

        Assert.False(running.IsCompleted);
        release.SetResult();
        await running.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.Equal(0, context.PostCount);
        Assert.Contains(SchedulerCoverageTests.Logs(logger), l => l.Message.Contains("completed queuing 1 jobs"));
    }

    [Fact]
    public async Task RunStartupJobsAsync_Does_Not_Capture_The_Synchronization_Context()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (sut, logger) = Create(new PendingJob(release.Task));
        await using var provider = new ServiceCollection().AddSingleton(sut).BuildServiceProvider();
        var host = new Mock<IHost>();
        host.SetupGet(h => h.Services).Returns(provider);
        var context = new CountingSynchronizationContext();
        var original = SynchronizationContext.Current;
        Task running;

        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            running = host.Object.RunStartupJobsAsync(TestContext.Current.CancellationToken);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(original);
        }

        Assert.False(running.IsCompleted);
        release.SetResult();
        await running.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.Equal(0, context.PostCount);
        Assert.Contains(SchedulerCoverageTests.Logs(logger), l => l.Message.Contains("completed queuing 1 jobs"));
    }

    private static (StartupJobInitializer Sut, Mock<ILogger> Logger) Create(params IStartupJob[] jobs)
    {
        var logger = new Mock<ILogger>();
        logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        var factory = new Mock<ILoggerFactory>();
        factory.Setup(f => f.CreateLogger(It.IsAny<string>())).Returns(logger.Object);
        return (new StartupJobInitializer(jobs, factory.Object), logger);
    }

    private sealed class PendingJob(Task completion) : IStartupJob
    {
        public Task ExecuteAsync(CancellationToken cancellationToken = default)
        {
            return completion;
        }
    }

    private sealed class CountingSynchronizationContext : SynchronizationContext
    {
        private int _postCount;

        public int PostCount => Volatile.Read(ref _postCount);

        public override void Post(SendOrPostCallback d, object? state)
        {
            Interlocked.Increment(ref _postCount);
            base.Post(d, state);
        }
    }

    private sealed class RecordingJob(List<string> order, string name, Exception? toThrow = null) : IStartupJob
    {
        public Task ExecuteAsync(CancellationToken cancellationToken = default)
        {
            order.Add(name);
            if (toThrow != null)
            {
                throw toThrow;
            }

            return Task.CompletedTask;
        }
    }
}
