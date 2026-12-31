---
description: "Run async startup jobs, such as database migrations, before a .NET app starts serving requests."
---

# Startup jobs

A startup job runs before the application starts to serve requests. A common use is a database migration.

```csharp
using CronScheduler.Extensions.StartupInitializer;

public class SeedJob : IStartupJob
{
    public Task ExecuteAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}
```

```csharp
builder.Services.AddStartupJob<SeedJob>();

var app = builder.Build();

await app.RunStartupJobsAsync();
await app.RunAsync();
```

You can also register a delegate:

```csharp
builder.Services.AddStartupJobInitializer(() => Task.CompletedTask);
```

Jobs run one after another. A job that throws is logged, and the next job runs. The host still starts.

On `netstandard2.0`, `CronScheduler.AspNetCore` adds `RunStartupJobsAsync` for `IWebHost`.
