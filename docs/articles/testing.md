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
