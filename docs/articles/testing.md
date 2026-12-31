---
description: "Test CronScheduler jobs and schedules with FakeTimeProvider."
---

# Testing

The scheduler reads time from `TimeProvider`. Register a `FakeTimeProvider` to move time in tests. It is in the `Microsoft.Extensions.TimeProvider.Testing` package.

```csharp
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;

var time = new FakeTimeProvider();

var builder = Host.CreateApplicationBuilder();
builder.Services.AddSingleton<TimeProvider>(time);
builder.Services.AddScheduler(ctx =>
    ctx.AddJob<ReportJob>(configure: o => o.CronSchedule = "0 * * * *"));

using var host = builder.Build();
await host.StartAsync();

// runs start in the background, and one advance can come before the scheduler is waiting.
// repeat the advance, with a short real wait, until your job's own signal arrives.
time.Advance(TimeSpan.FromHours(1));

await host.StopAsync();
```

Let the job report that it ran, for example with a `TaskCompletionSource`. Wait for that signal with a timeout. Do not rely on a fixed sleep.

## Assert on run history

Resolve `ISchedulerMonitor` from the test host to read the runs of a job. `GetRuns` returns the newest run first. A run is listed as `Running` until it ends, so wait for a finished record. Trigger the job before you advance the clock: a scheduled run that is still active makes `TriggerAsync` return `false` under the default `Skip` overlap policy. Add the two `using` directives at the top of the file, and put the rest after `host.StartAsync()` and before the `time.Advance` call.

```csharp
using CronScheduler.Extensions.Monitoring;
using CronScheduler.Extensions.Scheduler;

var control = host.Services.GetRequiredService<ISchedulerControl>();
var monitor = host.Services.GetRequiredService<ISchedulerMonitor>();

Assert.True(await control.TriggerAsync("ReportJob", CancellationToken.None));

using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
JobRunRecord? run;
while ((run = monitor.GetRuns("ReportJob").FirstOrDefault(r => r.Status != JobRunStatus.Running)) is null)
{
    await Task.Delay(10, timeout.Token);
}

Assert.Equal(JobRunStatus.Succeeded, run.Status);
```
