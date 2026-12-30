# Native AOT

The `net10.0` build is AOT compatible.

`AddJob<TJob>` works as is.

`AddJob<TJob, TJobOptions>` and `AddSchedulerJob<TJob, TJobOptions>` bind options with reflection, so they warn in trimmed and AOT apps. Use `AddJobWithBinding` and bind the options yourself. Turn on the configuration binding source generator in your project:

```xml
<EnableConfigurationBindingGenerator>true</EnableConfigurationBindingGenerator>
```

```csharp
using CronScheduler.Extensions.Scheduler;
using Microsoft.Extensions.Options;

builder.Services.AddScheduler(ctx =>
{
    ctx.AddJobWithBinding<GreetingJob, GreetingJobOptions>(
        (options, section) => section.Bind(options));
});

public class GreetingJobOptions : SchedulerOptions
{
    public string Greeting { get; set; } = string.Empty;
}

public class GreetingJob : IScheduledJob
{
    private readonly GreetingJobOptions _options;

    public GreetingJob(IOptionsMonitor<GreetingJobOptions> options) => _options = options.Get(nameof(GreetingJob));

    public string Name => nameof(GreetingJob);

    public Task ExecuteAsync(CancellationToken cancellationToken)
    {
        Console.WriteLine(_options.Greeting);
        return Task.CompletedTask;
    }
}
```

With `AddJobWithBinding` the options are bound first, then `configure` is applied, so `configure` wins.
