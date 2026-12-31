# Migration Guide

This document provide with direction for migration between different version of the library.

## Migration from 5.1.1 → 5.2.0

There is no breaking change. Without a store, the scheduler behaves as in 5.1.1.

### Opt in to a store

```bash
dotnet add package CronScheduler.Storage.Sqlite
```

```csharp
builder.Services.AddScheduler(b =>
{
    b.AddJob<ReportJob, ReportJobOptions>();
    b.UseSqliteStore("Data Source=cronscheduler.db");
});
```

For another database use `UseEntityFrameworkCoreStore` from `CronScheduler.Storage.EntityFrameworkCore`. For your own backend implement `ISchedulerOptionsStore`. See the [README](https://github.com/kdcllc/CronScheduler.AspNetCore#saving-schedules-and-pause-state).

### The stored row wins over appsettings

Configuration only seeds a missing row. After that, a change in `appsettings.json` does not override the row. To change a schedule with a store, do one of these:

- Use the dashboard, MCP or `IScheduleEditor`.
- Edit the row and increment its `Version`. Running instances ignore an edit that leaves `Version` unchanged; it is read at their next restart, or after a later write raises `Version`.
- Delete the row and restart all instances. A running instance that finds its row missing logs a Warning and keeps its last options and pause state; the row is seeded from configuration only at the next startup. An edit or pause made before the restart inserts the row again, and an instance that is still running may ignore the new row or apply it.

### Edits and pause state are saved

With a store, schedule edits and pause state survive restarts and are shared between instances. Before, they were kept in memory. An instance picks up changes made by another at the next poll (30 seconds by default).

### `tools/list` hides the tools from unauthorized callers

On your own `MapMcp` endpoint, `tools/list` no longer includes the CronScheduler tools for a caller who could not call them. With `AuthorizeToolCalls = false` they are listed for everyone.

## Migration from 5.1.0 → 5.1.1

### MCP tools authorize every call

The CronScheduler tools now check the authorization policy of the current endpoint, or the fallback policy, on every call. `MapCronSchedulerMcp` behaves as before. An app that adds the tools to its own MCP server with `WithCronSchedulerTools` must protect that endpoint:

```csharp
app.MapMcp("/mcp").RequireAuthorization();
```

If you authorize the callers yourself, or use a transport without an HTTP request such as stdio, opt out:

```csharp
builder.Services.AddMcpServer().WithCronSchedulerTools(o => o.AuthorizeToolCalls = false);
```

A custom stateful `MapMcp` with `PerSessionExecutionContext = true` refuses authorized callers too; turn that option off, or set `AuthorizeToolCalls = false` and authorize the callers yourself.

### Health check `configure` applies to one check

`AddHealthChecks().AddCronScheduler(configure:)` now configures only that check. Its options are named after the check: they start from the unnamed `Configure<CronSchedulerHealthCheckOptions>` values, and then `configure` is applied. Before, `configure` changed the unnamed options shared by every check. A `Configure<CronSchedulerHealthCheckOptions>(name, ...)` registered before `AddCronScheduler` is overwritten by the unnamed values. A check named with the empty default name shares the unnamed options.

## Migration from 5.0 → 5.1

There is no breaking change. Existing code compiles and runs.

### New dependency

`CronScheduler.Extensions` now depends on `Microsoft.Extensions.Diagnostics.HealthChecks`.

### Failed `AddOrUpdate`

A failed `AddOrUpdate` with a new job instance on a scheduled job no longer replaces the registered instance. A later options reload keeps the old one.

### Opt in to the dashboard

```bash
dotnet add package CronScheduler.Dashboard
```

```csharp
builder.Services.AddCronSchedulerDashboard();

app.MapCronSchedulerDashboard("/cron").RequireAuthorization();
```

### Opt in to the MCP endpoint

```bash
dotnet add package CronScheduler.Mcp
```

```csharp
builder.Services.AddCronSchedulerMcp();

app.MapCronSchedulerMcp().RequireAuthorization();
```

Both packages target `net10.0` only and need authentication that your app already configures. Both endpoints answer `403` without an authorization policy. See the [README](https://github.com/kdcllc/CronScheduler.AspNetCore#jobs-dashboard).

### Live schedule edits are not persisted

A schedule changed through `IScheduleEditor`, the dashboard or MCP is kept in memory, for one process instance. A restart loses it, and an options reload of the job replaces it, unless an options store is configured (5.2). Without a store, subscribe to `ScheduleChanged` to persist it yourself.

## Migration from 4.x → 5.0

`IScheduledJob` did not change, so existing jobs still compile. Some defaults and behaviors did change. Job settings below can be set in configuration (`SchedulerJobs:{jobName}`) or with `configure`.

### Overlapping runs are skipped by default

- What changed: `SchedulerOptions.OverlapPolicy` defaults to `Skip`. A due occurrence is dropped while a run of the same job is active.
- Why: 4.x started a second copy of a slow job.
- Opt out: `OverlapPolicy = Allow` (4.x behavior). `QueueOne` keeps one pending run.

```csharp
ctx.AddJob<TestJob>(configure: o => o.OverlapPolicy = OverlapPolicy.Allow);
```

### Each run gets its own DI scope

- What changed: `SchedulerOptions.UseScopePerRun` defaults to `true`. A job added with `AddJob` is built again for each run.
- Why: scoped services, such as a `DbContext`, now work in jobs.
- Opt out: `UseScopePerRun = false`. The job is built once from the root provider, as in 4.x. Do this if the job keeps state in fields. Startup validation builds a factory job from the root provider at host start, the runs reuse that instance, and it is disposed with the host. With `ValidateScopes`, a factory that resolves a scoped service then fails at start.

```csharp
ctx.AddJob<TestJob>(configure: o => o.UseScopePerRun = false);
```

### The scheduler disposes factory results

- What changed: the scheduler disposes the job a factory returns. It does this after each run, or once at host disposal when `UseScopePerRun = false`. Startup validation also disposes the instance it builds when `UseScopePerRun = true`.
- Why: DI does not know about objects a factory creates.
- Opt out: a factory that returns a container-owned singleton must use `UseScopePerRun = false`. Without it, startup validation disposes the singleton before its first run. With `ValidateOnStart(false)`, the scheduler disposes it after its first run and after every later run.

```csharp
ctx.AddJob(
    sp => sp.GetRequiredService<MySingletonJob>(),
    o => o.UseScopePerRun = false);
```

### Invalid jobs fail startup

- What changed: the host does not start when a job is invalid. Invalid means: an unparsable `CronSchedule`, `H` without `CronJitterSeed`, no future occurrence, an unknown `CronTimeZone`, a job `Name` that differs from the registered name, or a job that cannot be built. All errors are listed in one exception. 4.x ran a job with an unknown time zone in local time.
- Why: a bad job should not be silent.
- Opt out: `ValidateOnStart(false)`.

```csharp
services.AddScheduler(ctx =>
{
    ctx.ValidateOnStart(false);
    ctx.AddJob<TestJob>();
});
```

### An empty CronSchedule fails startup

- What changed: an empty `CronSchedule` is a startup error. 4.x logged a warning and skipped the job.
- Why: a missing schedule is usually a configuration mistake.
- Opt out: `ValidateOnStart(false)` keeps the 4.x behavior. Use it if you disable jobs with an empty schedule.

### Startup validation builds each job once

- What changed: each job added with `AddJob` is constructed once during host start.
- Why: construction errors show up at startup.
- Opt out: `ValidateOnStart(false)`. Keep side effects out of job constructors.

### Missed occurrences are not replayed

- What changed: a scheduler that falls behind, or sees the clock jump forward, runs the job at most once. Then the normal schedule resumes.
- Why: 4.x replayed missed runs in a burst.
- Opt out: none.

### RunImmediately applies only once

- What changed: `RunImmediately` applies on the first registration only. It does not run again on configuration reload or on `AddOrUpdate` of an existing name.
- Why: a reload or a repeated call started extra runs.
- Replacement: call `ISchedulerControl.TriggerAsync(jobName)`.

### AddJob no longer registers IScheduledJob

- What changed: `AddJob` does not add an `IScheduledJob` service. `GetServices<IScheduledJob>()` no longer returns these jobs.
- Why: each run builds its own job.
- Replacement: use `ISchedulerRegistration.Jobs`.

```csharp
var jobs = services.GetRequiredService<ISchedulerRegistration>().Jobs;
```

`SchedulerTaskWrapper.ScheduledJob` is now a scheduler-owned proxy for these jobs. Do not cast it to your job type. An `IScheduledJob` you register yourself is still scheduled and runs unscoped. If it has the same name as an `AddJob` job, it is skipped and a Warning is logged.

### Native AOT annotations on generic options

- What changed: on `net10.0`, `AddJob<TJob, TJobOptions>` (both overloads) and `AddSchedulerJob<TJob, TJobOptions>` carry `[RequiresUnreferencedCode]` and `[RequiresDynamicCode]`. Trimmed and AOT apps get warnings.
- Why: these methods bind options with reflection.
- Replacement: `AddJobWithBinding`. Apps that are not trimmed need no change.

```csharp
ctx.AddJobWithBinding<TestJob, TestJobOptions>((options, section) => section.Bind(options));
```

Precedence differs. With `AddJob<TJob, TJobOptions>` configuration wins over `configure`. With `AddJobWithBinding` the options are bound first, then `configure` is applied, so `configure` wins.

### Bet.Extensions.Options was removed

- What changed: the library no longer depends on `Bet.Extensions.Options`.
- Why: it is not needed and blocked Native AOT.
- Replacement: if your app uses its types, such as `AddChangeTokenOptions`, add the package yourself.

### Background queue shutdown

- What changed: with `applicationOnStopWaitForTasksToComplete: true`, `StopAsync` waits for queued items without blocking a thread. The host shutdown timeout ends the wait.
- Why: the old `Thread.Sleep` loop could hang shutdown.
- Replacement: raise `HostOptions.ShutdownTimeout` if items need more time.

### A custom background queue is kept

- What changed: `IBackgroundTaskQueue` is registered with `TryAddSingleton`. A queue you register before `AddBackgroundQueuedService` is used.
- Why: the library should not replace your registration.
- Replacement: remove your registration to use the built-in queue. A custom queue with the wait enabled should report each queued item through `BackgroundTaskContext.RegisterTask`. Without it, the count of outstanding items only goes down. A stop before any item finishes does not wait for queued items; it cancels the token of the running item and waits for it to exit, up to the shutdown timeout. After an item has finished, every stop waits the full shutdown timeout.

### Other behavior changes

- A job that is due exactly now runs.
- A reload to an invalid or empty expression keeps the old schedule. A reload with an unknown `CronTimeZone` also keeps the previous schedule and logs an error; a job that started with an unknown zone (`ValidateOnStart(false)`) rejects reloads until the zone is fixed. A reload with a configuration value that cannot be bound, such as an unknown `OverlapPolicy`, also keeps the previous schedule and logs an error. A reload to a valid expression with no future occurrence removes the schedule.
- A job's `OperationCanceledException` at shutdown is logged at Error.

## Migration from 3.x to 4.x

- New `net10.0` target. Library target frameworks are now `net10.0` and `netstandard2.0`.
- Prerelease builds are published to nuget.org. Install them with `dotnet add package CronScheduler.Extensions --prerelease` and remove any custom prerelease package source from `NuGet.config`.
- **Target frameworks are now `net10.0` and `netstandard2.0`.** `net8.0` was removed because .NET 8 (and 9) reach end of support on 2026-11-10. Apps still on .NET 8/9 resolve the `netstandard2.0` build of CronScheduler.Extensions and should move to .NET 10.
- **CronScheduler.AspNetCore contains no API on net10.0** (its only type is the `IWebHost` extension). On .NET 10 reference **CronScheduler.Extensions directly**; CronScheduler.AspNetCore still references it transitively, so existing references keep working.
- **Breaking on net10.0:** `RunStartupJobsAsync(this IWebHost)` (CronScheduler.AspNetCore) is not available on net10.0 because `IWebHost` is obsolete. Call `RunStartupJobsAsync()` on `IHost`/`WebApplication` (CronScheduler.Extensions `StartupJobHostExtensions`). The `netstandard2.0` build keeps the `IWebHost` overload.
- The sample app's `Microsoft.Extensions.Http.Polly` was replaced by `Microsoft.Extensions.Http.Resilience` (`AddStandardResilienceHandler()`).
- All Microsoft.Extensions dependencies are 10.0.x on every target.
- `CronJitterSeed` is opt-in: the default `null` means no jitter and existing schedules are unchanged; an `H` schedule requires a seed.

### Cronos 0.13.0

CronScheduler now uses Cronos 0.13.0 instead of 0.8.x. Existing five-field and six-field expressions remain compatible. The upgrade adds:

- Deterministic schedule jitter using `H` and the optional `SchedulerOptions.CronJitterSeed` property.
- Cron macros such as `@hourly` and `@daily`, including jittered macro schedules when a seed is configured.
- Reverse schedule inspection through `SchedulerTaskWrapper.GetPreviousOccurrence`.
- Cronos fixes from versions 0.9 through 0.13, including nullable annotations, strong-named assemblies, expanded date ranges, and occurrence edge-case corrections.

To adopt jitter, add a stable integer seed and use `H` in the expression:

```json
{
  "CronSchedule": "H H * * * *",
  "CronJitterSeed": 1207
}
```

No configuration change is required for existing schedules. Do not use `H` without a seed; Cronos rejects that configuration.

## Migration from 2.x to 3.x version

- `ScheduledJob` class is removed from the library.

2.x job code:

```csharp
    public class TorahQuoteJob : ScheduledJob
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
            TorahVerses torahVerses) : base(options.CurrentValue)
        {
            _options = options.CurrentValue;
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _torahVerses = torahVerses ?? throw new ArgumentNullException(nameof(torahVerses));
        }

        public override async Task ExecuteAsync(CancellationToken cancellationToken)
        {
            var index = new Random().Next(_options.Verses.Length);
            var exp = _options.Verses[index];

            _torahVerses.Current = await _service.GetVersesAsync(exp, cancellationToken);
        }
    }
```

Now with 3.x job code:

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

- `IScheduledJob` properties were removed `CronSchedule`, `CronTimeZone`, `RunImmediately`

```csharp
     /// <summary>
    /// Forces the implementation of the required methods for the job.
    /// </summary>
    public interface IScheduledJob
    {
        /// <summary>
        /// The name of the executing job.
        /// In order for the <see cref="SchedulerOptions"/> options to work correctly make sure that the name is matched
        /// between the job and the named job options.
        /// </summary>
        string Name { get; }

        /// <summary>
        /// Job that will be executing on this schedule.
        /// </summary>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        Task ExecuteAsync(CancellationToken cancellationToken);
    }
```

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
            var jobName1 = "TestJob1";

            ctx.AddJob(
                sp =>
                {
                    var options = sp.GetRequiredService<IOptionsMonitor<SchedulerOptions>>().Get(jobName1);
                    return new TestJobDup(options, mockLoggerTestJob.Object);
                },
                options =>
                {
                    options.CronSchedule = "*/5 * * * * *";
                    options.RunImmediately = true;
                },
                jobName: jobName1);

            var jobName2 = "TestJob2";

            ctx.AddJob(
                sp =>
                {
                    var options = sp.GetRequiredService<IOptionsMonitor<SchedulerOptions>>().Get(jobName2);
                    return new TestJobDup(options, mockLoggerTestJob.Object);
                }, options =>
                {
                    options.CronSchedule = "*/5 * * * * *";
                    options.RunImmediately = true;
                },
                jobName: jobName2);
        });
```

## Migration from 1.x to 2.x version

Version 2.0 introduced new package that supports generic `IHost` and doesn't have dependencies on `AspNetCore`.

## Packages changes

- `CronScheduler.Extensions` contains the basic generic code for Cron Scheduler.
- `CronScheduler.AspNetCore` contains specific extensions for `AspNetCore` hosting.

## Namespaces Changed

- `using CronScheduler.AspNetCore;` to `using CronScheduler.Extensions.Scheduler;`

- `using CronScheduler.AspNetCore;` to `using CronScheduler.Extensions.StartupInitializer`
