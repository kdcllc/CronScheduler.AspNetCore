# CronScheduler.AspNetCore

[![Publish](https://github.com/kdcllc/CronScheduler.AspNetCore/actions/workflows/publish.yml/badge.svg?branch=master)](https://github.com/kdcllc/CronScheduler.AspNetCore/actions/workflows/publish.yml)
[![PR CI](https://github.com/kdcllc/CronScheduler.AspNetCore/actions/workflows/pr.yml/badge.svg)](https://github.com/kdcllc/CronScheduler.AspNetCore/actions/workflows/pr.yml)
[![CodeQL](https://github.com/kdcllc/CronScheduler.AspNetCore/actions/workflows/codeql.yml/badge.svg)](https://github.com/kdcllc/CronScheduler.AspNetCore/actions/workflows/codeql.yml)
[![CronScheduler.Extensions](https://img.shields.io/nuget/v/CronScheduler.Extensions.svg?label=CronScheduler.Extensions)](https://www.nuget.org/packages/CronScheduler.Extensions)
[![CronScheduler.Extensions preview](https://img.shields.io/nuget/vpre/CronScheduler.Extensions.svg?label=preview)](https://www.nuget.org/packages/CronScheduler.Extensions/absoluteLatest)
[![Downloads](https://img.shields.io/nuget/dt/CronScheduler.Extensions.svg)](https://www.nuget.org/packages/CronScheduler.Extensions)
[![CronScheduler.AspNetCore](https://img.shields.io/nuget/v/CronScheduler.AspNetCore.svg?label=CronScheduler.AspNetCore)](https://www.nuget.org/packages/CronScheduler.AspNetCore)
[![CronScheduler.AspNetCore preview](https://img.shields.io/nuget/vpre/CronScheduler.AspNetCore.svg?label=preview)](https://www.nuget.org/packages/CronScheduler.AspNetCore/absoluteLatest)
[![Downloads](https://img.shields.io/nuget/dt/CronScheduler.AspNetCore.svg)](https://www.nuget.org/packages/CronScheduler.AspNetCore)
[![CronScheduler.Dashboard](https://img.shields.io/nuget/v/CronScheduler.Dashboard.svg?label=CronScheduler.Dashboard)](https://www.nuget.org/packages/CronScheduler.Dashboard)
[![CronScheduler.Dashboard preview](https://img.shields.io/nuget/vpre/CronScheduler.Dashboard.svg?label=preview)](https://www.nuget.org/packages/CronScheduler.Dashboard/absoluteLatest)
[![Downloads](https://img.shields.io/nuget/dt/CronScheduler.Dashboard.svg)](https://www.nuget.org/packages/CronScheduler.Dashboard)
[![CronScheduler.Mcp](https://img.shields.io/nuget/v/CronScheduler.Mcp.svg?label=CronScheduler.Mcp)](https://www.nuget.org/packages/CronScheduler.Mcp)
[![CronScheduler.Mcp preview](https://img.shields.io/nuget/vpre/CronScheduler.Mcp.svg?label=preview)](https://www.nuget.org/packages/CronScheduler.Mcp/absoluteLatest)
[![Downloads](https://img.shields.io/nuget/dt/CronScheduler.Mcp.svg)](https://www.nuget.org/packages/CronScheduler.Mcp)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](https://github.com/kdcllc/CronScheduler.AspNetCore/blob/master/LICENSE)

**Documentation:** [kdcllc.github.io/CronScheduler.AspNetCore](https://kdcllc.github.io/CronScheduler.AspNetCore/)

*Preview (prerelease) packages are published to nuget.org. Install the latest preview with `dotnet add package CronScheduler.Extensions --prerelease`.*

![I Stand With Israel](https://raw.githubusercontent.com/kdcllc/CronScheduler.AspNetCore/master/img/IStandWithIsrael.png)

## Contents

- [Installation](https://github.com/kdcllc/CronScheduler.AspNetCore#installation)
- [Quick start](https://github.com/kdcllc/CronScheduler.AspNetCore#quick-start)
- [Saving schedules and pause state](https://github.com/kdcllc/CronScheduler.AspNetCore#saving-schedules-and-pause-state)
- [Monitoring and health checks](https://github.com/kdcllc/CronScheduler.AspNetCore#monitoring-and-health-checks)
- [Jobs dashboard](https://github.com/kdcllc/CronScheduler.AspNetCore#jobs-dashboard)
- [MCP server for AI agents](https://github.com/kdcllc/CronScheduler.AspNetCore#mcp-server-for-ai-agents)
- [AI agent skill](https://github.com/kdcllc/CronScheduler.AspNetCore#ai-agent-skill)
- [Demo applications](https://github.com/kdcllc/CronScheduler.AspNetCore#demo-applications)

## Summary

**Unlock the Power of Simplified Cron Scheduling in Your .NET Core Apps**

Introducing **CronScheduler**, a lightweight and easy-to-use library designed for modern .NET `IHost` applications.

Built with the KISS principle in mind, CronScheduler is a simplified alternative to Quartz Scheduler and its alternatives. With CronScheduler, you can easily schedule tasks using cron syntax and operate within any .NET Core GenericHost `IHost`, making setup and configuration a breeze.

But that's not all! We've also introduced **IStartupJob**, allowing for async initialization of critical processes before the host is ready to start. Run the registered startup jobs with `await app.RunStartupJobsAsync()` (or `host.RunStartupJobsAsync()`) before `RunAsync`. This means you can ensure your application is properly initialized and running smoothly, even in complex Kubernetes environments.

**Benefits:**

* Lightweight and easy-to-use library
* Simplified scheduling with cron syntax
* Operates within the .NET Generic Host (`IHost`)
* Async initialization support for critical processes with `IStartupJob`
* Deterministic schedule jitter to distribute load across jobs and instances
* Previous-occurrence lookup for schedule inspection and diagnostics
* No overlapping runs by default, and a new dependency injection scope for each run
* Trigger, pause and resume jobs at runtime
* Startup validation of job configuration
* Traces and metrics for OpenTelemetry
* Testable with `TimeProvider`, and ready for Native AOT
* Run history, a health check, a web dashboard and an MCP server for AI agents

**Join the CronScheduler community today and start simplifying your application's scheduling needs!**

>
> **Please refer to [Migration Guide](https://github.com/kdcllc/CronScheduler.AspNetCore/blob/master/Migration.md) for the upgrade.**
>
[![buymeacoffee](https://www.buymeacoffee.com/assets/img/custom_images/orange_img.png)](https://www.buymeacoffee.com/vyve0og)

## Paid help

Do you need help upgrading, integrating or running CronScheduler in production, such as moving from 4.x to 5.0's new overlap and scope defaults, or running jobs safely in Kubernetes with `IStartupJob`?
The maintainer, an engineer with more than 25 years of experience, does the work at King David Consulting LLC.
Use the [contact form](https://kingdavidconsulting.com/contact?utm_source=nuget&utm_medium=readme&utm_campaign=cronscheduler.aspnetcore) or read [SUPPORT.md](https://github.com/kdcllc/CronScheduler.AspNetCore/blob/master/SUPPORT.md).

## Give a Star! :star:

If you like or are using this project to learn or start your solution, please give it a star. Thanks!

## Installation

| Package | Version | Contents | Targets |
|---|---|---|---|
| [CronScheduler.Extensions](https://www.nuget.org/packages/CronScheduler.Extensions) | [![NuGet](https://img.shields.io/nuget/v/CronScheduler.Extensions.svg)](https://www.nuget.org/packages/CronScheduler.Extensions) | Scheduler, startup jobs, background queue, monitoring, health check | `net10.0`, `netstandard2.0` |
| [CronScheduler.AspNetCore](https://www.nuget.org/packages/CronScheduler.AspNetCore) | [![NuGet](https://img.shields.io/nuget/v/CronScheduler.AspNetCore.svg)](https://www.nuget.org/packages/CronScheduler.AspNetCore) | Legacy `IWebHost` extension | `net10.0`, `netstandard2.0` |
| [CronScheduler.Dashboard](https://www.nuget.org/packages/CronScheduler.Dashboard) | [![NuGet](https://img.shields.io/nuget/v/CronScheduler.Dashboard.svg)](https://www.nuget.org/packages/CronScheduler.Dashboard) | [Web dashboard and JSON API](https://github.com/kdcllc/CronScheduler.AspNetCore#jobs-dashboard) | `net10.0` |
| [CronScheduler.Mcp](https://www.nuget.org/packages/CronScheduler.Mcp) | [![NuGet](https://img.shields.io/nuget/v/CronScheduler.Mcp.svg)](https://www.nuget.org/packages/CronScheduler.Mcp) | [MCP endpoint for AI agents](https://github.com/kdcllc/CronScheduler.AspNetCore#mcp-server-for-ai-agents) | `net10.0` |
| [CronScheduler.Storage.EntityFrameworkCore](https://www.nuget.org/packages/CronScheduler.Storage.EntityFrameworkCore) | [![NuGet](https://img.shields.io/nuget/v/CronScheduler.Storage.EntityFrameworkCore.svg)](https://www.nuget.org/packages/CronScheduler.Storage.EntityFrameworkCore) | [Options store on any EF Core provider](https://github.com/kdcllc/CronScheduler.AspNetCore#saving-schedules-and-pause-state) | `net10.0` |
| [CronScheduler.Storage.Sqlite](https://www.nuget.org/packages/CronScheduler.Storage.Sqlite) | [![NuGet](https://img.shields.io/nuget/v/CronScheduler.Storage.Sqlite.svg)](https://www.nuget.org/packages/CronScheduler.Storage.Sqlite) | [SQLite options store](https://github.com/kdcllc/CronScheduler.AspNetCore#saving-schedules-and-pause-state) | `net10.0` |

- Install package for any .NET Generic Host (`IHost`) app, including ASP.NET Core `WebApplication` on .NET 10, with .NET CLI. `app.RunStartupJobsAsync()` comes from this package. Targets: `net10.0` and `netstandard2.0`.

```bash
    dotnet add package CronScheduler.Extensions
```

- Install `CronScheduler.AspNetCore` only if you need the legacy `IWebHost` extension on `netstandard2.0` (for example apps on .NET Framework via the netstandard2.0 build). It contains no API on `net10.0`; see the [Migration Guide](https://github.com/kdcllc/CronScheduler.AspNetCore/blob/master/Migration.md). Targets: `net10.0` and `netstandard2.0`.

```bash
    dotnet add package CronScheduler.AspNetCore
```

## Quick start

In an ASP.NET Core (`WebApplication`) project, install `CronScheduler.Extensions`, then write and register a job in `Program.cs`. The job's `Name` must match the name it is registered with, by default the class name.

```csharp
using CronScheduler.Extensions.Scheduler;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddScheduler(ctx => ctx.AddJob<ReportJob>());

var app = builder.Build();
await app.RunAsync();

public class ReportJob : IScheduledJob
{
    public string Name => nameof(ReportJob);

    public Task ExecuteAsync(CancellationToken cancellationToken) => Console.Out.WriteLineAsync("ReportJob ran");
}
```

Set the schedule in `appsettings.json`. Settings are read from `SchedulerJobs:{jobName}`.

```json
{ "SchedulerJobs": { "ReportJob": { "CronSchedule": "0 */5 * * * *", "CronTimeZone": "UTC", "RunImmediately": true } } }
```

See the full [Getting started](https://kdcllc.github.io/CronScheduler.AspNetCore/articles/getting-started.html) article.

## Cron schedules

CronScheduler uses [Cronos 0.13.0](https://github.com/HangfireIO/Cronos) to parse schedules and calculate occurrences. It supports standard five-field expressions, six-field expressions with seconds, macros, time zones, reversed ranges, `L`, `W`, `#`, and deterministic jitter with `H`.

Existing five-field and six-field schedules remain compatible. Use [crontab-generator.org](https://crontab-generator.org/) to generate basic expressions, and consult the [Cronos format reference](https://github.com/HangfireIO/Cronos#cron-format) for extended syntax.

### Cron format

Cron expression is a mask to define fixed times, dates and intervals. The mask consists of second (optional), minute, hour, day-of-month, month and day-of-week fields. All of the fields allow you to specify multiple values, and any given date/time will satisfy the specified Cron expression, if all the fields contain a matching value.

                                           Allowed values    Allowed special characters   Comment

    ┌───────────── second (optional)       0-59              * , - / H
    │ ┌───────────── minute                0-59              * , - / H
    │ │ ┌───────────── hour                0-23              * , - / H
    │ │ │ ┌───────────── day of month      1-31              * , - / H L W ?
    │ │ │ │ ┌───────────── month           1-12 or JAN-DEC   * , - / H
    │ │ │ │ │ ┌───────────── day of week   0-6 or SUN-SAT    * , - / H # L ?              Both 0 and 7 mean SUN
    │ │ │ │ │ │
    * * * * * *

Cronos also supports macros: `@every_second`, `@every_minute`, `@hourly`, `@daily`, `@midnight`, `@weekly`, `@monthly`, `@yearly`, and `@annually`.

### Deterministic schedule jitter

Cronos 0.13.0 supports the `H` character to deterministically distribute execution times. Configure `CronJitterSeed` whenever an expression contains `H`. The same expression and seed always produce the same schedule, making it suitable for spreading load without random behavior on restart.

```json
{
  "SchedulerJobs": {
    "TelemetryJob": {
      "CronSchedule": "H H * * * *",
      "CronJitterSeed": 1207,
      "CronTimeZone": "UTC",
      "RunImmediately": false
    }
  }
}
```

The seed also adds jitter to supported macros. For example, `@hourly` with a seed runs once per hour at deterministic minute and second offsets. Using `H` without `CronJitterSeed` is invalid and Cronos throws `MissingSeedException` during registration.

### Previous occurrences

Cronos 0.13.0 can calculate occurrences in reverse. Registered jobs expose this through `SchedulerTaskWrapper.GetPreviousOccurrence`:

```csharp
var registration = services.GetRequiredService<ISchedulerRegistration>();
var job = registration.Jobs[nameof(TelemetryJob)];
var previousRun = job.GetPreviousOccurrence(DateTimeOffset.UtcNow);
```

The calculation uses the job's configured time zone and does not change scheduler state.

## Overlap policy

`OverlapPolicy` sets what happens when a job is due while its previous run is still active.

- `Skip` (default): the occurrence is dropped.
- `Allow`: runs overlap. This is the 4.x behavior.
- `QueueOne`: one run waits and starts when the active run ends.

```json
{
  "SchedulerJobs": {
    "TestJob": {
      "CronSchedule": "*/10 * * * * *",
      "OverlapPolicy": "QueueOne"
    }
  }
}
```

A configuration reload updates a job's schedule and scheduler settings (`SchedulerOptions` members). A reload that cannot be applied keeps the previous schedule and logs an error: an empty or invalid expression, an unknown `CronTimeZone`, or a configuration value that cannot be bound, such as an unknown `OverlapPolicy`. Values your job reads from its own `IOptions<TJobOptions>` or `IOptionsMonitor<TJobOptions>` behave as in 4.x and are not promised to refresh. With an options store, a stored row wins over configuration for these settings.

## Scope per run and run context

Each run gets a new dependency injection scope, so a job can take scoped services in its constructor. Set `UseScopePerRun` to `false` to build the job once from the root provider.

The scheduler disposes the job a factory returns. A factory that returns a container-owned singleton must set `UseScopePerRun = false`.

Implement `IScheduledJobWithContext` to get details about each run.

```csharp
public class ReportJob : IScheduledJobWithContext
{
    private readonly ILogger<ReportJob> _logger;

    public ReportJob(ILogger<ReportJob> logger) => _logger = logger;

    public string Name => nameof(ReportJob);

    // the scheduler calls the context overload.
    public Task ExecuteAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task ExecuteAsync(JobExecutionContext context, CancellationToken cancellationToken)
    {
        _logger.LogInformation("Run {RunId} started by {Trigger}", context.RunId, context.Trigger);
        return Task.CompletedTask;
    }
}
```

## Trigger, pause and resume jobs

Inject `ISchedulerControl` to control jobs by name.

```csharp
public class JobAdmin
{
    private readonly ISchedulerControl _control;

    public JobAdmin(ISchedulerControl control) => _control = control;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        _control.Pause("ReportJob");

        // false: unknown job, the overlap policy dropped the run, or the host is stopping.
        var started = await _control.TriggerAsync("ReportJob", cancellationToken);

        _control.Resume("ReportJob");
    }
}
```

A manual run also works while a job is paused. Paused state is kept in memory unless an [options store](https://github.com/kdcllc/CronScheduler.AspNetCore#saving-schedules-and-pause-state) is configured. Missed occurrences are not replayed on resume.

## Saving schedules and pause state

An options store saves, per job: the scheduler options (`CronSchedule`, `CronTimeZone`, `CronJitterSeed`, `RunImmediately`, `OverlapPolicy`, `UseScopePerRun`), schedule edits and pause state. It does not save run history, or the extra properties of your options class.

**Default.** Options come from configuration. Edits and pause state are kept in memory. `appsettings.json` is never rewritten.

**SQLite** (`CronScheduler.Storage.Sqlite`):

```csharp
builder.Services.AddScheduler(b =>
{
    b.AddJob<ReportJob, ReportJobOptions>();
    b.UseSqliteStore("Data Source=cronscheduler.db");
});
```

**Any EF Core provider** (`CronScheduler.Storage.EntityFrameworkCore`):

```csharp
builder.Services.AddScheduler(b =>
{
    b.AddJob<ReportJob, ReportJobOptions>();
    b.UseEntityFrameworkCoreStore(
        db => db.UseSqlServer(connectionString),
        o => o.PollInterval = TimeSpan.FromSeconds(10));
});
```

- **Seeding.** When a job has no row, the valid options from configuration are saved. After that the stored row wins over `appsettings.json`.
- **Resume.** A job with `RunImmediately = true` that is paused before its immediate run has started, for example because it was stored as paused when the app restarted, runs at once when you resume it.
- **Polling.** Changes made by another instance or by hand are read every `PollInterval` (default 30 seconds, at least 1 second). `Timeout.InfiniteTimeSpan` turns polling off.
- **Schema.** The store's own context creates the database and table when they are missing (`EnsureCreated`, default `true`; set `false` to opt out). If your app uses migrations, map the table into your context with `modelBuilder.ApplyCronSchedulerStore()` and register it with `b.UseEntityFrameworkCoreStore<AppDbContext>()`. The store never creates tables for your context.

What happens on failure:

- A schedule edit that cannot be saved fails with "The schedule could not be saved to the options store. See the application log." The job keeps its schedule.
- A pause or resume that cannot be saved still applies in memory and is logged. It wins over the stored value and is retried on every store change and at least every 30 seconds until saved.
- An invalid row (bad cron expression or unknown time zone) is logged and left untouched. The job keeps its last valid options.

Also:

- A schedule edit writes only the schedule and time zone, a pause or resume only the paused flag.
- A manual database edit must increment `Version`, otherwise running instances ignore it until they restart or a later write raises `Version`.
- To reseed a job, delete its row and then restart **all** instances. An edit or pause before the restart inserts the row again, and an instance that is still running may ignore that row or apply it.

**Custom store.** Implement `ISchedulerOptionsStore` (namespace `CronScheduler.Extensions.Storage`) and register it with `b.UseOptionsStore<MyStore>()` or `b.UseOptionsStore(sp => new MyStore())`.

More in the [documentation](https://kdcllc.github.io/CronScheduler.AspNetCore/articles/storage.html).

## Startup validation

The host does not start when a job is invalid: an empty or unparsable `CronSchedule`, `H` without a seed, no future occurrence, an unknown `CronTimeZone`, a mismatched job name, or a job that cannot be built. Each `AddJob` job is built once to check it. Turn it off with `ValidateOnStart(false)`.

```csharp
builder.Services.AddScheduler(ctx =>
{
    ctx.ValidateOnStart(false);
    ctx.AddJob<ReportJob>();
});
```

## Telemetry

The library emits traces and metrics under the name `CronScheduler`. Metrics are `cronscheduler.job.duration`, `cronscheduler.job.active`, `cronscheduler.job.start_delay` and `cronscheduler.job.skipped`. The library does not depend on OpenTelemetry. To export, add the OpenTelemetry packages to your app.

```csharp
builder.Services.AddOpenTelemetry()
    .WithTracing(tracing => tracing.AddSource(CronSchedulerDiagnostics.ActivitySourceName))
    .WithMetrics(metrics => metrics.AddMeter(CronSchedulerDiagnostics.MeterName));
```

## Testing with FakeTimeProvider

The scheduler reads time from `TimeProvider`. Register a `FakeTimeProvider` from the `Microsoft.Extensions.TimeProvider.Testing` package to move time in tests.

```csharp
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

## Native AOT

The `net10.0` build is AOT compatible. `AddJob<TJob>` works as is. For custom options use `AddJobWithBinding` and bind them yourself, with the configuration binding source generator (`EnableConfigurationBindingGenerator`).

```csharp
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

## Monitoring and health checks

`AddScheduler` registers two services in `CronScheduler.Extensions.Monitoring`:

- `ISchedulerMonitor`: `GetJobs`, `GetJob`, `GetRuns` (newest first), `GetNextOccurrences` and `GetStartupJobs`.
- `IScheduleEditor`: `Validate` (changes nothing), `UpdateSchedule` and the `ScheduleChanged` event, for apps that want to persist an edit. Bad schedule input returns a result with `Succeeded` set to `false` and an `Error`.

```csharp
app.MapGet("/jobs", (ISchedulerMonitor monitor) => monitor.GetJobs()).RequireAuthorization();
```

Run history is kept in memory. Configure it with `services.Configure<SchedulerMonitorOptions>`.

| `SchedulerMonitorOptions` | Default | Meaning |
|---|---|---|
| `HistorySize` | `50` | Runs kept per job, 1 to 1000 |
| `CaptureExceptionDetails` | `true` | Keep the full exception text in `ErrorDetail` |
| `MaxErrorDetailLength` | `8192` | Longest `ErrorDetail`, 256 to 65536 |

Exception details can hold sensitive data such as file paths, and the dashboard and the MCP tools return them. Set `CaptureExceptionDetails` to `false` to omit `ErrorDetail`; the error type and message are still recorded, and a message can itself hold sensitive text.

> **Production:** set `SchedulerMonitorOptions.CaptureExceptionDetails = false` to keep stack traces out of the dashboard and the MCP tools.

**State is per process instance.** Manual triggers, run history and startup job results are held in memory. So are pause state and live schedule edits by default: they are not shared across replicas, are lost on restart, and an options reload of a job replaces a live edit of its schedule. With an [options store](https://github.com/kdcllc/CronScheduler.AspNetCore#saving-schedules-and-pause-state), edits and pause state are shared and survive restarts.

The health check reports jobs that fail repeatedly and failed startup jobs. It requires `AddScheduler`.

```csharp
builder.Services.AddHealthChecks().AddCronScheduler();

app.MapHealthChecks("/health");
```

`AddCronScheduler` takes `name` (default `cronscheduler`), `tags` and `configure`. `configure` applies to that check only: its options are named after the check, start from the unnamed `Configure<CronSchedulerHealthCheckOptions>` values, and then `configure` runs. A `Configure<CronSchedulerHealthCheckOptions>(name, ...)` registered before `AddCronScheduler` is overwritten by the unnamed values. A check named with the empty default name shares the unnamed options.

| `CronSchedulerHealthCheckOptions` | Default | Meaning |
|---|---|---|
| `DegradedFailureThreshold` | `1` | Consecutive failures that report `Degraded` |
| `UnhealthyFailureThreshold` | `3` | Consecutive failures that report `Unhealthy` |
| `IgnorePausedJobs` | `true` | Paused jobs do not affect the status |
| `FailedStartupJobIsDegraded` | `true` | A failed startup job reports `Degraded` |

## Jobs dashboard

![CronScheduler dashboard](https://raw.githubusercontent.com/kdcllc/CronScheduler.AspNetCore/master/img/dashboard.png)

The `CronScheduler.Dashboard` package (`net10.0`) serves a web page and a JSON API from your app: job state, search and filter, run history, next occurrences, trigger, pause and resume, live schedule edits and startup job results.

```bash
dotnet add package CronScheduler.Dashboard
```

After `AddScheduler`, two lines add the dashboard:

```csharp
builder.Services.AddCronSchedulerDashboard();

app.MapCronSchedulerDashboard("/cron").RequireAuthorization("CronAdmins");
```

The app supplies authentication and the policy; the package has no login page. A complete `Program.cs` with cookie authentication:

```csharp
using CronScheduler.Extensions.Scheduler;
using Microsoft.AspNetCore.Authentication.Cookies;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie();
builder.Services.AddAuthorizationBuilder().AddPolicy("CronAdmins", p => p.RequireRole("admin"));
builder.Services.AddScheduler(b => b.AddJob<CleanupJob>(configure: o => o.CronSchedule = "0 * * * *"));
builder.Services.AddCronSchedulerDashboard(o => o.Title = "My jobs");

var app = builder.Build();
app.MapCronSchedulerDashboard("/cron").RequireAuthorization("CronAdmins");
await app.RunAsync();

public class CleanupJob : IScheduledJob
{
    public string Name => nameof(CleanupJob);

    public Task ExecuteAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
```

### Why it fails closed

The dashboard can run, pause and reschedule jobs, so it is never open by default, including in Development. With no authorization policy on the endpoint (no `RequireAuthorization` and no fallback policy), or with `AllowAnonymous`, every request gets `403`.

A host that calls `UseRouting()` explicitly must call `app.UseAuthorization()` after it, otherwise protected endpoints return `500`. Do not set `SuppressCheckForUnhandledSecurityMetadata` to hide that error.

### Dashboard options

Set them with `AddCronSchedulerDashboard(o => ...)`.

| `CronSchedulerDashboardOptions` | Default | Meaning |
|---|---|---|
| `Title` | `CronScheduler` | Title shown by the dashboard |
| `ReadOnly` | `false` | Reject trigger, pause, resume and schedule changes with `403` |
| `AllowScheduleEdits` | `true` | Allow schedule changes |
| `RefreshIntervalSeconds` | `5` | How often the page reloads its data, 1 to 300 |

### Dashboard JSON API

Paths are relative to the mapped pattern (`/cron` by default). Every endpoint is behind the same authorization. Every `POST` and `PUT` also needs the header `X-CronScheduler-Dashboard: 1`, otherwise it gets `400`.

| Method | Path | Description |
|---|---|---|
| `GET` | `/` | The dashboard page |
| `GET` | `/assets/{file}` | Script and style sheet of the page |
| `GET` | `/api/config` | `title`, `readOnly`, `allowScheduleEdits`, `refreshIntervalSeconds`, `version`, `captureExceptionDetails` |
| `GET` | `/api/jobs` | All jobs |
| `GET` | `/api/jobs/{name}` | One job, `404` when unknown |
| `GET` | `/api/jobs/{name}/runs` | Run history, newest first |
| `GET` | `/api/jobs/{name}/occurrences` | Next times; `?count=` 1 to 100, default 5 |
| `GET` | `/api/startup-jobs` | Startup job results |
| `POST` | `/api/jobs/{name}/trigger` | Run now; returns `{ "accepted": true }` or `false` |
| `POST` | `/api/jobs/{name}/pause` | Pause; `204` |
| `POST` | `/api/jobs/{name}/resume` | Resume; `204` |
| `POST` | `/api/schedule/validate` | Check a schedule: `{ "cronSchedule": "0 * * * *", "cronTimeZone": "UTC", "count": 5 }`; an omitted zone means the server's local time zone |
| `PUT` | `/api/jobs/{name}/schedule` | Change a schedule: `{ "cronSchedule": "0 * * * *", "cronTimeZone": "UTC" }` with `Content-Type: application/json`; omit `cronTimeZone` to keep the job's current time zone; `400` when invalid |

Each job route also has a form that takes the name in the query, which reaches names that a path segment cannot hold, such as `.`, `..` or one with a backslash. The dashboard page uses these. A missing or empty `name` gets `400`.

| Method | Path |
|---|---|
| `GET` | `/api/job?name=`, `/api/job/runs?name=`, `/api/job/occurrences?name=&count=` |
| `POST` | `/api/job/trigger?name=`, `/api/job/pause?name=`, `/api/job/resume?name=` |
| `PUT` | `/api/job/schedule?name=` |

## MCP server for AI agents

The `CronScheduler.Mcp` package (`net10.0`) exposes the jobs to AI agents over the [Model Context Protocol](https://modelcontextprotocol.io/), using stateless streamable HTTP.

```bash
dotnet add package CronScheduler.Mcp
```

```csharp
builder.Services.AddCronSchedulerMcp(o => o.ReadOnly = true);

app.MapCronSchedulerMcp().RequireAuthorization(); // default path /mcp/cronscheduler
```

`MapCronSchedulerMcp` fails closed like the dashboard: without an authorization policy every request gets `403`. Call `AddScheduler` first. The note about `UseRouting()` in [Why it fails closed](https://github.com/kdcllc/CronScheduler.AspNetCore#why-it-fails-closed) applies here too.

A `POST` to the `MapCronSchedulerMcp` endpoint whose content type is not JSON, or names an unsupported charset, gets `415`.

An app with its own MCP server can add only the tools with `WithCronSchedulerTools` on its `IMcpServerBuilder`. `AuthorizeToolCalls` (default `true`) then protects the jobs: each tool call is checked against the authorization policy of the current endpoint, or the fallback policy, and returns a tool error when there is no policy, the endpoint allows anonymous access, the caller does not meet the policy, or there is no HTTP request (as with stdio). Chain `RequireAuthorization` on your `MapMcp`:

```csharp
builder.Services.AddMcpServer()
    .WithHttpTransport(o => o.Stateless = true)
    .WithCronSchedulerTools();

app.MapMcp("/mcp").RequireAuthorization();
```

Set `AuthorizeToolCalls = false` only when your application authorizes the callers itself, for example with stdio or its own middleware. With it off, anyone who reaches your endpoint can run and pause jobs.

```csharp
builder.Services.AddMcpServer()
    .WithHttpTransport(o => o.Stateless = true)
    .WithCronSchedulerTools(o => o.AuthorizeToolCalls = false);
```

- With `AuthorizeToolCalls` on (the default), the `tools/list` result of an unauthorized caller does not include the CronScheduler tools.
- On your own stateful `MapMcp` with `PerSessionExecutionContext = true`, tool calls are refused even for authorized callers.
- With the legacy SSE transport, the guard sees the context of the SSE `GET` request, not of the `POST` that carries the call.

| `CronSchedulerMcpOptions` | Default | Meaning |
|---|---|---|
| `ReadOnly` | `false` | Register only the read tools |
| `AllowScheduleEdits` | `false` | Add `update_job_schedule` (no effect when `ReadOnly`) |
| `MaxRuns` | `20` | Default and maximum number of runs from `get_job_runs`, 1 to 100 |
| `AuthorizeToolCalls` | `true` | Authorize every tool call (see above) |

| Tool | Arguments | Available |
|---|---|---|
| `list_jobs` | none | always |
| `get_job` | `name` | always |
| `get_job_runs` | `name`, `limit` (optional) | always |
| `get_next_occurrences` | `name`, `count` (default 5) | always |
| `list_startup_jobs` | none | always |
| `validate_schedule` | `cronSchedule`, `cronTimeZone` (optional; an omitted zone means the server's local time zone), `count` (default 5) | always |
| `trigger_job` | `name` | unless `ReadOnly` |
| `pause_job` | `name` | unless `ReadOnly` |
| `resume_job` | `name` | unless `ReadOnly` |
| `update_job_schedule` | `name`, `cronSchedule`, `cronTimeZone` (optional; omit `cronTimeZone` to keep the job's current time zone) | `AllowScheduleEdits` and not `ReadOnly` |

### Connect a client

The examples use a bearer token, so the app needs a scheme that accepts it, such as JWT bearer. Replace the URL with yours. Never commit a token.

Claude Code:

```bash
claude mcp add --transport http cronscheduler https://localhost:5001/mcp/cronscheduler --header "Authorization: Bearer $CRON_TOKEN"
```

VS Code, `.vscode/mcp.json`:

```json
{
  "inputs": [{ "type": "promptString", "id": "cron-token", "description": "CronScheduler MCP bearer token", "password": true }],
  "servers": {
    "cronscheduler": {
      "type": "http",
      "url": "https://localhost:5001/mcp/cronscheduler",
      "headers": { "Authorization": "Bearer ${input:cron-token}" }
    }
  }
}
```

Cursor, `.cursor/mcp.json`:

```json
{
  "mcpServers": {
    "cronscheduler": {
      "url": "https://localhost:5001/mcp/cronscheduler",
      "headers": { "Authorization": "Bearer ${env:CRON_TOKEN}" }
    }
  }
}
```

## AI agent skill

An Agent Skill in [`skills/cronscheduler`](https://github.com/kdcllc/CronScheduler.AspNetCore/tree/master/skills/cronscheduler) teaches coding agents how to use the library. Get it in one of these ways.

With the [skills](https://skills.sh/) CLI:

```bash
npx skills add kdcllc/CronScheduler.AspNetCore
```

As a Claude Code plugin:

```text
/plugin marketplace add kdcllc/CronScheduler.AspNetCore
/plugin install cronscheduler@cronscheduler
```

From the NuGet cache: the `CronScheduler.Extensions` package carries the skill that matches its version. It is not added to your project; copy it, for example into the Claude Code skills folder:

```bash
mkdir -p .claude/skills
cp -r ~/.nuget/packages/cronscheduler.extensions/<version>/skills/cronscheduler .claude/skills/
```

Or paste this into your `AGENTS.md` or `.github/copilot-instructions.md`:

```markdown
## CronScheduler

This project schedules jobs with CronScheduler. Before you add or change a job, the dashboard,
the MCP endpoint or health checks, read the skill in the NuGet cache:
`~/.nuget/packages/cronscheduler.extensions/<version>/skills/cronscheduler/SKILL.md`
(online: https://github.com/kdcllc/CronScheduler.AspNetCore/tree/master/skills/cronscheduler).

- A job's `Name` must equal the name it is registered with (by default the class name).
- Each job reads `SchedulerJobs:{jobName}` from configuration and needs a `CronSchedule`.
- Always chain `RequireAuthorization` on the dashboard and MCP endpoints.
- Run history is per process instance, and so are pause state and live schedule edits unless an options store is configured.
```

## Demo Applications

- [CronSchedulerWorker](https://github.com/kdcllc/CronScheduler.AspNetCore/tree/master/src/CronSchedulerWorker) - this example demonstrates how to use `CronScheduler` with new Microsoft .NET Core Workers Template
- [CronSchedulerApp](https://github.com/kdcllc/CronScheduler.AspNetCore/tree/master/src/CronSchedulerApp) - this example demonstrates how to use `CronScheduler` with AspNetCore applications. It also hosts the dashboard at `/cron` behind its Identity login and requires the `Admin` role; in Development it seeds a demo admin ([how to sign in](https://github.com/kdcllc/CronScheduler.AspNetCore/tree/master/src/CronSchedulerApp#jobs-dashboard)).
- [CronSchedulerDashboardSample](https://github.com/kdcllc/CronScheduler.AspNetCore/tree/master/src/CronSchedulerDashboardSample) - a minimal API app with the dashboard, the MCP endpoint and the health check, with demo jobs and demo-only authentication, which signs in only loopback requests in Development and refuses requests with forwarding headers (`X-Forwarded-For`, `X-Forwarded-Host`, `Forwarded`, `X-Original-For`). Run it with `dotnet run --project src/CronSchedulerDashboardSample` and open <http://localhost:5080/cron/>.

There are two ways that options and jobs can be registered within the Scheduler Jobs.

1. The basic and most effective way to register is via `IConfiguration`

This job registration is assuming that the name of the job and options name are the same.

```csharp
    services.AddScheduler(ctx =>
    {
        ctx.AddJob<TestJob>();
    });
```

2. The complex factory registration of the same cron job with different options

```csharp
services.AddScheduler(ctx =>
{
    foreach (var jobName in new[] { "TestJob1", "TestJob2" })
    {
        ctx.AddJob(
            sp => new NamedJob(jobName, sp.GetRequiredService<ILogger<NamedJob>>()),
            options =>
            {
                options.CronSchedule = "*/5 * * * * *";
                options.RunImmediately = true;
            },
            jobName: jobName);
    }
});

// the job name must match the registered name.
public class NamedJob : IScheduledJob
{
    private readonly ILogger<NamedJob> _logger;

    public NamedJob(string name, ILogger<NamedJob> logger)
    {
        Name = name;
        _logger = logger;
    }

    public string Name { get; }

    public Task ExecuteAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("{Name} is running", Name);
        return Task.CompletedTask;
    }
}
```

## Sample code for a scheduled job and its dependencies

```csharp
    public class TorahQuoteJob : IScheduledJob
    {
        private readonly TorahQuoteJobOptions _options;
        private readonly TorahVerses _torahVerses;
        private readonly TorahService _service;

        /// <summary>
        /// Initializes a new instance of the <see cref="TorahQuoteJob"/> class.
        /// </summary>
        /// <param name="options"></param>
        /// <param name="service"></param>
        /// <param name="torahVerses"></param>
        public TorahQuoteJob(
            IOptionsMonitor<TorahQuoteJobOptions> options,
            TorahService service,
            TorahVerses torahVerses)
        {
            _options = options.Get(Name);
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _torahVerses = torahVerses ?? throw new ArgumentNullException(nameof(torahVerses));
        }

        // job name and options name must match.
        public string Name { get; } = nameof(TorahQuoteJob);

        public async Task ExecuteAsync(CancellationToken cancellationToken)
        {
            var index = new Random().Next(_options.Verses.Length);
            var exp = _options.Verses[index];

            _torahVerses.Current = await _service.GetVersesAsync(exp, cancellationToken);
        }
    }
```

Then register this service within the `Program.cs`:

```csharp
var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddScheduler(builder =>
{
    builder.Services.AddSingleton<TorahVerses>();
    builder.Services
        .AddHttpClient<TorahService>()
        .AddStandardResilienceHandler();

    builder.AddJob<TorahQuoteJob, TorahQuoteJobOptions>();
    builder.Services.AddScoped<UserService>();
    builder.AddJob<UserJob, UserJobOptions>();

    builder.AddUnobservedTaskExceptionHandler(sp =>
    {
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("CronJobs");
        return (sender, args) =>
        {
            logger?.LogError(args.Exception?.Message);
            args.SetObserved();
        };
    });
});

builder.Services.AddBackgroundQueuedService(applicationOnStopWaitForTasksToComplete: true);
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

builder.Services.AddStartupJob<SeedDatabaseStartupJob>();
builder.Services.AddStartupJob<TestStartupJob>();

builder.Logging.AddConsole();
builder.Logging.AddDebug();
builder.Logging.AddConfiguration(builder.Configuration.GetSection("Logging"));

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseCookiePolicy();
app.UseAuthentication();
app.UseRouting();

app.MapControllers();
app.MapDefaultControllerRoute();
app.MapRazorPages();

await app.RunStartupJobsAsync();
await app.RunAsync();
```


## `IStartupJob` to assist with async jobs initialization before the application starts

Startup jobs run against the modern `IHost` abstraction. A common use case is ensuring a database is created and migrated before the application begins serving requests.
This library makes it possible by simply doing the following:

- In the `Program.cs` file add the following:

```csharp
var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddStartupJob<SeedDatabaseStartupJob>();
builder.Services.AddStartupJob<TestStartupJob>();

var app = builder.Build();

// Configure the HTTP request pipeline.
await app.RunStartupJobsAsync();
await app.RunAsync();
```
## Background Queues

In some instances of the application the need for queuing of the tasks is required. In order to enable this add the following in `Program.cs`.

```csharp
    builder.Services.AddBackgroundQueuedService();
```

Then add sample async task to be executed by the Queued Hosted Service.

```csharp

    public class MyService
    {
        private readonly IBackgroundTaskQueue _taskQueue;

        public MyService(IBackgroundTaskQueue taskQueue)
        {
            _taskQueue = taskQueue;
        }

        public void RunTask()
        {
            _taskQueue.QueueBackgroundWorkItem(async (token)=>
            {
                // run some task
                await Task.Delay(TimeSpan.FromSeconds(10), token);
            });
        }
    }
```

## Running tests and code coverage

```bash
dotnet test --project test/CronScheduler.UnitTest/CronScheduler.UnitTest.csproj -c Release --coverage --coverage-output-format cobertura --coverage-output coverage.cobertura.xml
python3 build/coverage-check.py "TestResults/coverage.cobertura.xml"
```

Pull request CI fails when line coverage of the library assemblies (`CronScheduler.Extensions`, `CronScheduler.Dashboard`, `CronScheduler.Mcp`, `CronScheduler.Storage.EntityFrameworkCore`, `CronScheduler.Storage.Sqlite`; `CronScheduler.AspNetCore` has no code on `net10.0`) drops below 80% or one of them has no lines in the report, and writes the coverage summary to the job page. Pass `--min` to [`build/coverage-check.py`](https://github.com/kdcllc/CronScheduler.AspNetCore/blob/master/build/coverage-check.py) to override the threshold locally. Pull request CI also runs `python3 build/check-skill.py`, which checks that the identifiers named in the agent skill exist.

## Contributing

[Issues](https://github.com/kdcllc/CronScheduler.AspNetCore/issues) and [pull requests](https://github.com/kdcllc/CronScheduler.AspNetCore/pulls) are welcome on GitHub. Before you open a pull request, run these checks locally:

```bash
dotnet build CronScheduler.sln -c Release
dotnet test CronScheduler.sln
dotnet format CronScheduler.sln --verify-no-changes
```

For coverage, see [Running tests and code coverage](https://github.com/kdcllc/CronScheduler.AspNetCore#running-tests-and-code-coverage).

## License

[MIT License](https://github.com/kdcllc/CronScheduler.AspNetCore/blob/master/LICENSE)
