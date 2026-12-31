---
description: "Install CronScheduler, write your first cron job in .NET and configure its schedule."
---

# Getting started

## Install

```bash
dotnet add package CronScheduler.Extensions
```

The package targets `net10.0` and `netstandard2.0`. Add `CronScheduler.AspNetCore` only if you need the `IWebHost` startup extension on `netstandard2.0`.

## Write a job

A job implements `IScheduledJob`. Its `Name` must match the name it is registered with. By default that is the class name.

```csharp
using CronScheduler.Extensions.Scheduler;

public class ReportJob : IScheduledJob
{
    private readonly ILogger<ReportJob> _logger;

    public ReportJob(ILogger<ReportJob> logger) => _logger = logger;

    public string Name => nameof(ReportJob);

    public Task ExecuteAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Report");
        return Task.CompletedTask;
    }
}
```

## Register it

```csharp
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddScheduler(ctx => ctx.AddJob<ReportJob>());

var app = builder.Build();
await app.RunAsync();
```

## Set the schedule

Settings are read from `SchedulerJobs:{jobName}`.

```json
{
  "SchedulerJobs": {
    "ReportJob": {
      "CronSchedule": "0 */5 * * * *",
      "CronTimeZone": "UTC",
      "RunImmediately": true
    }
  }
}
```

The host does not start if a job is invalid. See [Jobs and options](jobs-and-options.md).

## Optional packages

- [Dashboard](dashboard.md): the `CronScheduler.Dashboard` package, a web page to view and control jobs.
- [MCP endpoint](mcp.md): the `CronScheduler.Mcp` package, tools for AI agents.
- [Storage](storage.md): the `CronScheduler.Storage.Sqlite` and `CronScheduler.Storage.EntityFrameworkCore` packages, to save schedule edits and pause state.

`CronScheduler.Extensions` itself includes [monitoring](monitoring.md) and an [AI agent skill](ai-agent-skill.md).
