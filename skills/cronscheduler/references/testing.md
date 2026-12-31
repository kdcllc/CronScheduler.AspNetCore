# Testing

Test a job's logic by calling `ExecuteAsync` directly. Test scheduling with `FakeTimeProvider` from the `Microsoft.Extensions.TimeProvider.Testing` package. The host comes from the `Microsoft.Extensions.Hosting` package.

```csharp
using CronScheduler.Extensions.Scheduler;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;

var time = new FakeTimeProvider();
var ran = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

var builder = Host.CreateApplicationBuilder();
builder.Services.AddSingleton<TimeProvider>(time);
builder.Services.AddScheduler(b => b.AddJob(
    _ => new SignalJob(ran),
    o =>
    {
        o.CronSchedule = "0 * * * *";
        o.CronTimeZone = "UTC";
    }));

using var host = builder.Build();
await host.StartAsync();

// One advance can come before the scheduler is waiting, so repeat until the job signals.
for (var i = 0; i < 100 && !ran.Task.IsCompleted; i++)
{
    time.Advance(TimeSpan.FromHours(1));
    await Task.WhenAny(ran.Task, Task.Delay(50));
}

await ran.Task.WaitAsync(TimeSpan.FromSeconds(5));
await host.StopAsync();

public class SignalJob : IScheduledJob
{
    private readonly TaskCompletionSource _ran;

    public SignalJob(TaskCompletionSource ran) => _ran = ran;

    public string Name => nameof(SignalJob);

    public Task ExecuteAsync(CancellationToken cancellationToken)
    {
        _ran.TrySetResult();
        return Task.CompletedTask;
    }
}
```

To assert on outcomes, read `ISchedulerMonitor.GetRuns` after the signal; the record may still be `Running` for a moment, so poll with a timeout. To run a job without waiting for its schedule, call `ISchedulerControl.TriggerAsync`.
