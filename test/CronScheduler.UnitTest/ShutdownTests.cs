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

public class ShutdownTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StopAsync_Waits_For_A_Running_Job(bool manual)
    {
        var job = new ProbeJob();
        job.Block();
        await using var h = SchedulerHarness.Create(Instance(job));
        await h.StartAsync();
        if (manual)
        {
            await h.Control.TriggerAsync(job.Name, TestContext.Current.CancellationToken);
            await UntilAsync(() => job.Runs == 1);
        }
        else
        {
            await h.AdvanceUntilAsync(() => job.Runs == 1);
        }

        var stopping = h.StopAsync(CancellationToken.None);
        await SettleAsync();
        Assert.False(stopping.IsCompleted);

        job.Release();

        await stopping.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(0, job.Active);
        Assert.False(await h.Control.TriggerAsync(job.Name, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task StopAsync_Cancels_And_Awaits_Runs_When_The_Control_Stop_Throws()
    {
        var scheduled = new ProbeJob();
        scheduled.Block();
        var manual = new ThrowingCancelJob();
        await using var h = SchedulerHarness.Create(s =>
        {
            Instance(scheduled)(s);
            s.AddSingleton<IScheduledJob>(manual);
            s.Configure<SchedulerOptions>(manual.Name, Cron("0 0 * * *"));
        });
        await h.StartAsync();
        await h.AdvanceUntilAsync(() => scheduled.Runs == 1);
        Assert.True(await h.Control.TriggerAsync(manual.Name, TestContext.Current.CancellationToken));
        await manual.Started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        var service = h.Services.GetServices<IHostedService>().OfType<SchedulerHostedService>().Single();

        var stopping = service.StopAsync(CancellationToken.None);
        await SettleAsync();
        Assert.False(stopping.IsCompleted);
        Assert.True(service.ExecuteTask!.IsCompleted);

        scheduled.Release();
        manual.Release.SetResult();

        await Assert.ThrowsAsync<AggregateException>(
            () => stopping.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.Equal(0, scheduled.Active);
    }

    [Fact]
    public async Task StopAsync_Returns_When_Its_Token_Is_Cancelled()
    {
        var job = new ProbeJob();
        job.Block();
        await using var h = SchedulerHarness.Create(Instance(job));
        await h.StartAsync();
        await h.AdvanceUntilAsync(() => job.Runs == 1);
        using var token = new CancellationTokenSource();

        var stopping = h.StopAsync(token.Token);
        await SettleAsync();
        Assert.False(stopping.IsCompleted);
        await token.CancelAsync();

        await stopping.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(1, job.Active);
        job.Release();
    }

    [Fact]
    public async Task Queue_Stop_Waits_For_A_Long_Item_Until_It_Finishes()
    {
        await using var h = Queue();
        var (queue, context, service) = await StartQueueAsync(h);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled = true;
        queue.QueueBackgroundWorkItem(async token =>
        {
            await release.Task;
            cancelled = token.IsCancellationRequested;
        });

        var stopping = service.StopAsync(CancellationToken.None);
        await SettleAsync();
        Assert.False(stopping.IsCompleted);
        release.SetResult();

        await stopping.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.False(cancelled);
        Assert.Equal(0, context.Count);
    }

    [Fact]
    public async Task Queue_Stop_Returns_With_A_Warning_When_The_Stop_Token_Fires()
    {
        await using var h = Queue();
        var (queue, context, service) = await StartQueueAsync(h);
        queue.QueueBackgroundWorkItem(token => Task.Delay(Timeout.Infinite, token));
        using var stopToken = new CancellationTokenSource();

        var stopping = service.StopAsync(stopToken.Token);
        await SettleAsync();
        Assert.False(stopping.IsCompleted);
        await stopToken.CancelAsync();

        await stopping.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        var warning = Assert.Single(h.Logs.Entries, e => e.Level == LogLevel.Warning);
        Assert.Contains("1 tasks not completed", warning.Message);

        // the cancelled item still leaves the count.
        await UntilAsync(() => context.Count == 0, "the cancelled item to be counted off");
    }

    [Fact]
    public async Task Queue_Keeps_Running_And_Stops_After_A_Failed_Item_With_A_Throwing_Callback()
    {
        await using var h = Queue();
        var (queue, context, service) = await StartQueueAsync(h);
        var next = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        queue.QueueBackgroundWorkItem(
            _ => throw new InvalidOperationException("item"),
            "bad",
            _ => throw new InvalidOperationException("callback"));
        queue.QueueBackgroundWorkItem(_ =>
        {
            next.SetResult();
            return Task.CompletedTask;
        });

        await next.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await service.StopAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.Equal(0, context.Count);
        Assert.Contains(h.Logs.Entries, e => e.Exception?.Message == "callback");
        Assert.Contains(h.Logs.Entries, e => e.Exception?.Message == "item");
    }

    [Fact]
    public async Task Queue_Contexts_Are_Independent_Per_Host_And_Registered_Once()
    {
        var services = new ServiceCollection();
        services.AddBackgroundQueuedService();
        services.AddBackgroundQueuedService();
        Assert.Single(services, d => d.ServiceType == typeof(BackgroundTaskContext));

        await using var first = Queue();
        await using var second = Queue();
        var one = first.Services.GetRequiredService<BackgroundTaskContext>();
        var two = second.Services.GetRequiredService<BackgroundTaskContext>();

        first.Services.GetRequiredService<IBackgroundTaskQueue>().QueueBackgroundWorkItem(_ => Task.CompletedTask);

        Assert.NotSame(one, two);
        Assert.Equal(1, one.Count);
        Assert.Equal(0, two.Count);
    }

    private static SchedulerHarness Queue()
    {
        return SchedulerHarness.Create(s =>
        {
            s.AddSingleton(Moq.Mock.Of<IHostApplicationLifetime>());
            s.AddBackgroundQueuedService(applicationOnStopWaitForTasksToComplete: true);
        });
    }

    private static async Task<(IBackgroundTaskQueue Queue, BackgroundTaskContext Context, IHostedService Service)> StartQueueAsync(SchedulerHarness h)
    {
        var service = h.Services.GetServices<IHostedService>().OfType<QueuedHostedService>().Single();
        await service.StartAsync(TestContext.Current.CancellationToken);

        return (h.Services.GetRequiredService<IBackgroundTaskQueue>(), h.Services.GetRequiredService<BackgroundTaskContext>(), service);
    }

    private sealed class ThrowingCancelJob : IScheduledJob
    {
        public string Name => nameof(ThrowingCancelJob);

        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task ExecuteAsync(CancellationToken cancellationToken)
        {
            using var registration = cancellationToken.Register(() => throw new InvalidOperationException("cancel callback"));
            Started.SetResult();
            await Release.Task;
        }
    }
}
