---
name: cronscheduler
description: Use the CronScheduler library in .NET apps. Use when adding a cron, scheduled, recurring or background job to a .NET or ASP.NET Core app, implementing IScheduledJob, working with the CronScheduler.Extensions or CronScheduler.AspNetCore packages, running async startup jobs, adding the jobs dashboard, exposing jobs to AI agents over MCP, or adding job health checks, telemetry or tests.
---

# CronScheduler

In-process cron scheduler for the .NET Generic Host, built on Cronos. An optional options store saves schedules, edits and pause state in a database.

## When to use

- Recurring work inside one app process, described by a cron expression.
- One-time async initialization before the host serves (`IStartupJob`).
- A small in-memory background work queue.

## When not to use

- Jobs that must survive restarts, or run exactly once across many instances. There is no distributed lock and history is in memory: every instance runs its own schedule. An [options store](references/storage.md) keeps only options, schedule edits and pause state.
- Workflows with retries, dependencies or durable queues. Add retries inside the job, or use a durable job system.

## References

- [jobs-and-options.md](references/jobs-and-options.md): read when registering jobs, choosing options, or using the control, monitor or registration APIs.
- [cron-expressions.md](references/cron-expressions.md): read when writing or checking a schedule.
- [storage.md](references/storage.md): read when schedule edits or pause state must survive restarts or be shared by instances.
- [dashboard.md](references/dashboard.md): read when adding or securing the web dashboard or calling its JSON API.
- [mcp.md](references/mcp.md): read when exposing jobs to AI agents.
- [testing.md](references/testing.md): read when writing tests for jobs.
- [troubleshooting.md](references/troubleshooting.md): read when the host fails to start, a job does not run, or an endpoint returns an error.

## Packages

```bash
dotnet add package CronScheduler.Extensions   # scheduler, startup jobs, queue, monitoring, health check (net10.0, netstandard2.0)
dotnet add package CronScheduler.AspNetCore   # only for the legacy IWebHost extension on netstandard2.0; no API on net10.0
dotnet add package CronScheduler.Dashboard    # web dashboard and JSON API (net10.0)
dotnet add package CronScheduler.Mcp          # MCP endpoint for AI agents (net10.0)
dotnet add package CronScheduler.Storage.Sqlite               # SQLite options store (net10.0)
dotnet add package CronScheduler.Storage.EntityFrameworkCore  # options store for any EF Core provider (net10.0)
```

## Quick start

`Program.cs` of an ASP.NET Core app:

```csharp
using CronScheduler.Extensions.Scheduler;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddScheduler(b => b.AddJob<ReportJob, ReportJobOptions>());

var app = builder.Build();
await app.RunAsync();

public class ReportJobOptions : SchedulerOptions
{
    public string Recipient { get; set; } = string.Empty;
}

public class ReportJob : IScheduledJobWithContext
{
    private readonly ReportJobOptions _options;
    private readonly ILogger<ReportJob> _logger;

    public ReportJob(IOptionsMonitor<ReportJobOptions> options, ILogger<ReportJob> logger)
    {
        _options = options.Get(nameof(ReportJob)); // options are named after the job
        _logger = logger;
    }

    public string Name => nameof(ReportJob); // must equal the registered name

    public Task ExecuteAsync(CancellationToken cancellationToken) => Task.CompletedTask; // not called by the scheduler

    public Task ExecuteAsync(JobExecutionContext context, CancellationToken cancellationToken)
    {
        _logger.LogInformation("Run {RunId} ({Trigger}) for {Recipient}", context.RunId, context.Trigger, _options.Recipient);
        return Task.CompletedTask;
    }
}
```

`appsettings.json`; each job reads `SchedulerJobs:{jobName}`:

```json
{
  "SchedulerJobs": {
    "ReportJob": {
      "CronSchedule": "0 */5 * * * *",
      "CronTimeZone": "UTC",
      "RunImmediately": false,
      "Recipient": "ops-team"
    }
  }
}
```

Implement `IScheduledJob` (only `Name` and `ExecuteAsync`) when the run context is not needed. Always pass the cancellation token on.

## Decision guide

| Question | Setting |
|---|---|
| Due while the previous run is active | `OverlapPolicy`: `Skip` (default, drop it), `Allow` (run in parallel), `QueueOne` (one waits) |
| Scoped services such as a `DbContext` | `UseScopePerRun` = `true` (default): a new scope and job instance per run. `false` builds the job once from the root provider |
| Run once when the app starts | `RunImmediately` = `true` (default `false`) |
| Time zone | `CronTimeZone`: IANA or Windows id. Unset means the machine's local zone, so set it explicitly |
| Field count | 5 fields is minute-based; 6 fields puts seconds first |
| Spread load across instances | `H` in the expression plus `CronJitterSeed` |

## Startup jobs

```csharp
using CronScheduler.Extensions.StartupInitializer;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddStartupJob<WarmupJob>();

var app = builder.Build();
await app.RunStartupJobsAsync(); // before RunAsync, otherwise startup jobs never run
await app.RunAsync();

public class WarmupJob : IStartupJob
{
    public Task ExecuteAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}
```

A failing startup job is logged and recorded, and the remaining ones still run; the exception does not stop the host. `AddStartupJobInitializer(Func<Task>)` registers a delegate instead of a class.

## Background queue

```csharp
using CronScheduler.Extensions.BackgroundTask;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddBackgroundQueuedService(applicationOnStopWaitForTasksToComplete: true);

var app = builder.Build();
app.MapPost("/emails", (IBackgroundTaskQueue queue) =>
{
    queue.QueueBackgroundWorkItem(token => Task.Delay(100, token), "send-email");
    return Results.Accepted();
});
await app.RunAsync();
```

Items run one at a time, in order, and are lost if the process stops.

## Control at runtime

`ISchedulerControl`: `TriggerAsync(jobName)`, `Pause`, `Resume`, `IsPaused`. `TriggerAsync` returns `false` for an unknown job, a run dropped by the overlap policy, or a stopping host. A paused job can still be triggered. Missed occurrences are not replayed. Pause state is in memory unless an [options store](references/storage.md) is configured.

## Monitoring and schedule edits

- `ISchedulerMonitor`: `GetJobs`, `GetJob`, `GetRuns` (newest first), `GetNextOccurrences`, `GetStartupJobs`.
- `IScheduleEditor`: `Validate` (no change), `UpdateSchedule`, event `ScheduleChanged`. Both methods return a `ScheduleUpdateResult` with `Succeeded`, `Error`, `CronTimeZone` and `NextOccurrences`; bad input does not throw.
- By default edits are in memory, for one process instance; a restart or an options reload of the job replaces them. With an [options store](references/storage.md) they are saved and shared.
- In a live edit, omit `cronTimeZone` to keep the job's current time zone. For `Validate`, an omitted zone means the server's local time zone.
- History size and error capture: `SchedulerMonitorOptions` (`HistorySize` 50, `CaptureExceptionDetails` true, `MaxErrorDetailLength` 8192).

## Dashboard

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

The dashboard fails closed: with no authorization policy on the endpoint (no `RequireAuthorization` and no fallback policy), or with `AllowAnonymous`, every request gets 403. It can run, pause and reschedule jobs, so it is never open by default.

A host that calls `UseRouting()` explicitly must call `app.UseAuthorization()` after it, or endpoints with authorization metadata return 500. Never set `SuppressCheckForUnhandledSecurityMetadata` to hide that error.

The app needs its own way to sign users in; the package has no login page.

## MCP endpoint

```csharp
// needs: dotnet add package Microsoft.AspNetCore.Authentication.JwtBearer
using CronScheduler.Extensions.Scheduler;
using Microsoft.AspNetCore.Authentication.JwtBearer;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddAuthorization();
builder.Services.AddScheduler(b => b.AddJob<SyncJob>(configure: o => o.CronSchedule = "0 * * * *"));
builder.Services.AddCronSchedulerMcp(o => o.ReadOnly = true);

var app = builder.Build();
app.MapCronSchedulerMcp().RequireAuthorization(); // default path /mcp/cronscheduler, POST only
await app.RunAsync();

public class SyncJob : IScheduledJob
{
    public string Name => nameof(SyncJob);

    public Task ExecuteAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
```

It fails closed like the dashboard. Tools:

- Always: `list_jobs`, `get_job`, `get_job_runs`, `get_next_occurrences`, `list_startup_jobs`, `validate_schedule`.
- Unless `ReadOnly`: `trigger_job`, `pause_job`, `resume_job`.
- Only with `AllowScheduleEdits` = `true` (default `false`) and not `ReadOnly`: `update_job_schedule`.

If restore reports NU1903 ([GHSA-jhxf-6qff-p2jg](https://github.com/advisories/GHSA-jhxf-6qff-p2jg)) for `Microsoft.Bcl.Cryptography`, which `Microsoft.AspNetCore.Authentication.JwtBearer` brings in transitively, add a direct reference to a patched `Microsoft.Bcl.Cryptography` 10.0.x: `dotnet add package Microsoft.Bcl.Cryptography --version "10.0.*"`.

## Health check

```csharp
using CronScheduler.Extensions.Scheduler;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddScheduler(b => b.AddJob<PingJob>(configure: o => o.CronSchedule = "* * * * *"));
builder.Services.AddHealthChecks().AddCronScheduler(configure: o => o.UnhealthyFailureThreshold = 5);

var app = builder.Build();
app.MapHealthChecks("/health");
await app.RunAsync();

public class PingJob : IScheduledJob
{
    public string Name => nameof(PingJob);

    public Task ExecuteAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
```

Consecutive failures drive the status: `DegradedFailureThreshold` 1, `UnhealthyFailureThreshold` 3. `IgnorePausedJobs` and `FailedStartupJobIsDegraded` are `true` by default. It requires `AddScheduler`. `configure` applies to that check only, on top of the unnamed `Configure<CronSchedulerHealthCheckOptions>` values, so a second check with another `name` can have its own thresholds. A check named with the empty default name shares the unnamed options.

## Telemetry

Activity source and meter are both named `CronScheduler` (`CronSchedulerDiagnostics.ActivitySourceName`, `CronSchedulerDiagnostics.MeterName`). Metrics: `cronscheduler.job.duration`, `cronscheduler.job.active`, `cronscheduler.job.start_delay`, `cronscheduler.job.skipped`. Tags: `cronscheduler.job.name`, `cronscheduler.job.trigger`. With OpenTelemetry, call `AddSource` and `AddMeter` with those names.

## Native AOT

`AddJob<TJob>` works as is. Reflection-bound options (`AddJob<TJob, TOptions>`) are not trim safe: use `AddJobWithBinding` and set `EnableConfigurationBindingGenerator` in the project file.

```csharp
builder.Services.AddScheduler(b => b.AddJobWithBinding<ReportJob, ReportJobOptions>(
    (options, section) => section.Bind(options)));
```

## Testing

Register a `FakeTimeProvider` as `TimeProvider` before `AddScheduler`, then advance it until the job signals. See [testing.md](references/testing.md).

## Pitfalls

- [ ] `Name` equals the registered name (the class name unless `jobName` is passed).
- [ ] A `CronSchedule` exists for every job; startup validation stops the host otherwise.
- [ ] Options are read with `IOptionsMonitor<T>.Get(jobName)`, not the unnamed instance.
- [ ] `CronTimeZone` is set explicitly.
- [ ] `RunStartupJobsAsync` is called when startup jobs are registered.
- [ ] Dashboard and MCP endpoints chain `RequireAuthorization`.
- [ ] With several instances, each runs every job; make jobs idempotent or run the scheduler in one instance.
