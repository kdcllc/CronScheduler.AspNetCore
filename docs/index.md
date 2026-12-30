# CronScheduler

CronScheduler runs cron jobs inside any .NET Generic Host (`IHost`). It also runs async startup jobs and a background task queue. It is a small alternative to Quartz.

## Install

```bash
dotnet add package CronScheduler.Extensions
```

## Quick start

In a console project, also add the Generic Host package:

```bash
dotnet add package Microsoft.Extensions.Hosting
```

```csharp
using CronScheduler.Extensions.Scheduler;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddScheduler(s => s.AddJob<HelloJob>(configure: o => o.CronSchedule = "*/10 * * * * *"));
await builder.Build().RunAsync();

public class HelloJob : IScheduledJob
{
    public string Name => nameof(HelloJob);
    public Task ExecuteAsync(CancellationToken cancellationToken) { Console.WriteLine("Hello"); return Task.CompletedTask; }
}
```

## Links

- [Getting started](articles/getting-started.md)
- [Migrating to 5.0](articles/migration-5.md)
- [API reference](api/index.md)
- [Support](articles/support.md)
- [GitHub](https://github.com/kdcllc/CronScheduler.AspNetCore)
- [NuGet](https://www.nuget.org/packages/CronScheduler.Extensions)
