
Change Log
===============================================================================

Version 5.2.0

- Added: `ISchedulerOptionsStore`, `StoredJobOptions` and `SchedulerBuilder.UseOptionsStore` in `CronScheduler.Extensions.Storage` and `Microsoft.Extensions.DependencyInjection`, to save job options, schedule edits and pause state. The default store is still configuration, with edits in memory.
- Added: new package `CronScheduler.Storage.EntityFrameworkCore` (`net10.0`) with `UseEntityFrameworkCoreStore`, `ApplyCronSchedulerStore` for your own `DbContext`, and `CronSchedulerStoreOptions` (`PollInterval` 30 seconds, `EnsureCreated` `true`, `TableName` `CronSchedulerJobs`, `Schema` none).
- Added: new package `CronScheduler.Storage.Sqlite` (`net10.0`) with `UseSqliteStore`.
- Added: with a store, configuration seeds a missing row; after that the stored row wins. Schedule edits and pause state survive restarts and are shared between instances through polling.
- Added: store failure behavior. A schedule edit that cannot be saved fails and leaves the job unchanged. A pause or resume that cannot be saved applies in memory, is logged and is retried. An unreadable or invalid row is logged and the job keeps its last valid options.
- Added: a stored pause is applied before `IHost.StartAsync` returns, so a job paused in the store is never seen running and a `Resume` issued right after start is kept.
- Added: an options reload does not publish options older than a schedule edit made meanwhile, so the store and the running job agree on the schedule.
- Added: starting against an existing database that has other tables but not the store's table creates the table without logging an error for the probe.
- Added: the dashboard sample can keep edits in SQLite; set `Storage:Sqlite` to a connection string.
- Changed: `tools/list` no longer includes the CronScheduler tools for a caller who could not call them. With `AuthorizeToolCalls = false` they are listed for everyone.
- Changed: the dashboard schedule confirmation says the change lasts until restart unless a persistent options store is configured; the MCP `pause_job` and `update_job_schedule` descriptions say when changes are saved.
- Changed: the `docker-compose` demo publishes its ports on `127.0.0.1` only and no longer starts an unused SQL Server.
- Fixed: the health check's per-check options copy every property of the unnamed options.
- Fixed: the dashboard builds links correctly on a path that starts with `//`, shows `<1 ms` for sub-millisecond runs, shows the short job type name, wraps time zone names after `/`, shows `-` instead of the old next run time for a paused job, and no longer repeats the 401 message in the schedule preview.
- Fixed: a cancellation during MCP tool authorization is not logged as an error.
- Fixed: the `CronSchedulerApp` sample logs a failed demo user, admin or role seed.
- Fixed: the dashboard sample's demo sign-in also refuses requests with an `X-Real-IP` header.
- Fixed: the agent skill check reads interpolation holes with `:`, more code fence languages and `Type.Member` references.
- Maintenance: more tests for the MCP guard, the authorization of the dashboard and MCP endpoints and the scheduler wake-up; pull request CI runs the dashboard JavaScript tests; the coverage gate includes the two storage packages.

Version 5.1.1

- Fixed: `AddJob<TJob, SchedulerOptions>` registers and runs the job; it crashed with a stack overflow.
- Fixed: `AddHealthChecks().AddCronScheduler(configure:)` applies to that check only, starting from the unnamed `Configure<CronSchedulerHealthCheckOptions>` values, instead of changing every check. A check named with the empty default name shares the unnamed options.
- Fixed: a run cancelled by shutdown is logged at Information and is no longer sent to the unobserved-exception handler.
- Fixed: `JobSnapshot.JobType` of a job registered by interface or abstract type with a factory is the runtime type after the first run.
- Fixed: a live schedule edit no longer races with a reload or removal of the job, and an edit with no future occurrence returns a clear error.
- Fixed: a `POST` to the `MapCronSchedulerMcp` endpoint without a `Content-Type`, or with an unsupported charset, returns `415`; it returned `500`.
- Fixed: a cancelled `trigger_job` call returns a tool error and is not logged as an error.
- Fixed: the MCP tool descriptions state the duration format, that error fields can hold stack traces, and which time zone an omitted `cronTimeZone` means.
- Fixed: the dashboard reaches jobs named `.` or `..`, shows readable durations and short startup job names, labels the time zone of the times shown, shows one session-expired message with a reload link, shows the current zone as the placeholder of the schedule editor, shows job tables as cards on narrow screens, and starts its base address with a single slash.
- Fixed: the dashboard schedule editor stays disabled until the job has loaded.
- Fixed: the dashboard sample's demo sign-in refuses requests that carry forwarding headers.
- Changed: the CronScheduler MCP tools authorize every call by default, on any MCP endpoint, so `WithCronSchedulerTools` on your own `MapMcp` needs an authorization policy. Set `CronSchedulerMcpOptions.AuthorizeToolCalls = false` to opt out.
- Changed: the `CronSchedulerApp` sample dashboard requires the `Admin` role, with a demo admin in Development.
- Changed: the dashboard API has query-string job routes (`/api/job?name=`), and `GET /api/config` returns `captureExceptionDetails`; the job page says under a run's error details that they are captured because `CaptureExceptionDetails` is on.
- Maintenance: CI jobs have timeouts, the coverage gate fails on a package with no lines, pull request CI checks the identifiers named in the agent skill, and a sample build warning is fixed.

Version 5.1.0

Added:

- Monitoring API in `CronScheduler.Extensions.Monitoring`, registered by `AddScheduler`: `ISchedulerMonitor` (job snapshots, next occurrences), `IScheduleEditor` (validate and change schedules in memory, `ScheduleChanged` event), bounded in-memory run history (`SchedulerMonitorOptions`) and startup job results.
- Health check: `AddHealthChecks().AddCronScheduler()`.
- New package `CronScheduler.Dashboard` (`net10.0`): web dashboard and JSON API that refuse every request without an authorization policy.
- New package `CronScheduler.Mcp` (`net10.0`): MCP endpoint and tools for AI agents.
- Agent skill in `skills/cronscheduler`, packed into the `CronScheduler.Extensions` package, and a Claude Code plugin marketplace.
- `CronSchedulerDashboardSample`, and the dashboard in `CronSchedulerApp` behind Identity.

Changed:

- `CronScheduler.Extensions` now depends on `Microsoft.Extensions.Diagnostics.HealthChecks`.
- A failed `AddOrUpdate` with a new job instance on a scheduled job no longer replaces the registered instance; a later options reload keeps the old one.

Version 5.0.1

- Fixed: a configuration reload with an unknown `CronTimeZone` keeps the previous schedule and logs an error, instead of moving the job to local time. A job that started with an unknown zone rejects reloads until the zone is fixed.
- Fixed: a configuration reload with a value that cannot be bound, for example an unknown `OverlapPolicy`, logs an error and keeps the previous schedule.
- Fixed: `RunImmediately` is no longer lost when the first `AddOrUpdate` of a job fails or has an empty `CronSchedule`.
- Fixed: an error is logged when a running job has no future occurrence left.
- Fixed: the scheduler still cancels and awaits running jobs at shutdown when a cancellation callback of a manual run throws.
- Fixed: a paused job no longer starts a cron or immediate run that was due as it was paused, and an immediate run that did not start stays due after `Resume`.
- Fixed: `Pause` that races with `Remove` no longer leaves the removed name paused.
- Fixed: the trace span of a pending `QueueOne` run is parented to the activity that queued it. The run no longer inherits the baggage and ambient activity of an earlier run.
- Fixed: the instance that startup validation builds from a factory with `UseScopePerRun = false` is now the one the runs use, and it is disposed with the host.
- Fixed: on the `net10.0` build, when the host starts services concurrently, job validation now runs before any service starts.
- Fixed: a job registered under two names that cannot be built is reported once by startup validation.
- Fixed: a dispose error after a failed run is logged and no longer replaces the exception of the job.
- Fixed: a very large `ApplicationOnStopWaitTimeout` of the background queue no longer throws during shutdown.
- Fixed: the startup job runner no longer resumes on the caller's synchronization context between jobs.
- Changed: an exception from your own `IOptionsMonitor<SchedulerOptions>.OnChange` callback during a reload is now logged, instead of being thrown from `IConfigurationRoot.Reload()`.
- Changed: with `ValidateScopes`, a factory job with `UseScopePerRun = false` that resolves a scoped service now fails at host start instead of at its first run.
- Changed: the background queue and startup job catches (not scheduled job runs) no longer swallow `OutOfMemoryException`. An `OutOfMemoryException` in a background queue item or a startup job now propagates.
- Maintenance: CodeQL results for generated code are filtered out, pull request CI checks the code format, the documentation pages workflow is updated, and code quality findings in tests and samples are fixed.

Version 5.0.0

- Added `OverlapPolicy` (`Skip`, `Allow`, `QueueOne`) on `SchedulerOptions`.
- Added a new dependency injection scope for each run (`SchedulerOptions.UseScopePerRun`).
- Added `IScheduledJobWithContext` and `JobExecutionContext` (job name, run id, trigger, scheduled and start time, services).
- Added `ISchedulerControl` to trigger, pause and resume jobs by name.
- Added startup validation of all jobs (`SchedulerBuilder.ValidateOnStart`).
- Added traces and metrics through the `CronScheduler` `ActivitySource` and `Meter`; names are in `CronSchedulerDiagnostics`.
- Added `TimeProvider` support, so tests can drive the scheduler with `FakeTimeProvider`.
- Added Native AOT support on `net10.0` (`IsAotCompatible`), `SchedulerBuilder.AddJobWithBinding` and an AOT canary in CI.
- Fixed: `AddJob<T>` and factory jobs work under trimming and Native AOT.
- Fixed: jobs with custom `TJobOptions` now pick up a new schedule on configuration reload.
- Fixed: the host shutdown waits for running jobs, bounded by the host shutdown timeout.
- Fixed: every unhandled job exception is logged at Error, with the job name and run id. This includes `OperationCanceledException` at shutdown.
- Fixed: a failed background queue item no longer blocks shutdown, and a failing `onException` callback no longer stops the queue.
- Fixed: background queue state is per service collection, not static.
- Fixed: a cron expression with no future occurrence no longer crashes with a `Nullable` error.
- Changed: an invalid or empty schedule on configuration reload keeps the previous schedule and logs an error. A valid expression with no future occurrence removes the schedule.
- Changed: a job that is due exactly now runs.
- Changed: the scheduler sleeps until the next occurrence (at most 30 seconds) instead of polling every second. A direct change to `SchedulerTaskWrapper.NextRunTime` can take up to 30 seconds to be seen.
- Changed: a `cronscheduler.job.skipped` listener that attaches late receives the occurrences skipped since the pause in one burst.
- Changed: logging uses `[LoggerMessage]` source generation.
- Breaking: the default overlap policy is `Skip`. Use `OverlapPolicy = Allow` for the 4.x behavior.
- Breaking: each run gets its own dependency injection scope. Use `UseScopePerRun = false` for the 4.x behavior.
- Breaking: the host fails to start when a job is invalid, for example when its time zone is unknown. Use `ValidateOnStart(false)` to opt out.
- Breaking: an empty `CronSchedule` fails startup. 4.x skipped the job with a warning, and some apps use this to disable a job. `ValidateOnStart(false)` keeps the 4.x behavior.
- Breaking: missed occurrences are not replayed. A scheduler that falls behind runs the job at most once.
- Breaking: `RunImmediately` no longer runs again on configuration reload or on `AddOrUpdate` of an existing job.
- Breaking: the `Bet.Extensions.Options` dependency is removed, so this transitive package disappears.
- Breaking: on `net10.0` both generic `AddJob<TJob, TJobOptions>` overloads and `AddSchedulerJob<TJob, TJobOptions>` carry `[RequiresUnreferencedCode]` and `[RequiresDynamicCode]`. Use `AddJobWithBinding` for Native AOT.
- Breaking: `AddJob` no longer registers an `IScheduledJob` service. Use `ISchedulerRegistration.Jobs`.
- Changed: an `IScheduledJob` service with the same name as an `AddJob` job is skipped, and a Warning is logged.
- Breaking: startup validation builds each `AddJob` job once.
- Breaking: the background queue `StopAsync` waits for queued items asynchronously, instead of a `Thread.Sleep` loop on application stopping. The host shutdown timeout bounds the wait.
- Breaking: the scheduler disposes the job a factory returns. A factory that returns a container-owned singleton needs `UseScopePerRun = false`.
- Breaking: `IBackgroundTaskQueue` is registered with `TryAddSingleton`, so a queue the app registers first is used.
- Breaking: for `AddJob` jobs, `SchedulerTaskWrapper.ScheduledJob` is a scheduler-owned proxy, not your job instance.
- Added a DocFX documentation site published to GitHub Pages.
- Updated the samples with scoped jobs, run context, job control endpoints (development only) and OpenTelemetry.
- Updated dependencies, including Microsoft.Extensions 10.0.16, and removed vulnerable and deprecated packages. `netstandard2.0` adds `Microsoft.Bcl.TimeProvider` and `System.Diagnostics.DiagnosticSource`.
- Fixed the `Quartz` package tag and added `OpenTelemetry` and `NativeAOT` tags.
- Added SUPPORT.md and a "Paid help" section in the README (shown on nuget.org); the packages stay free under the MIT license.

Version 4.0.0 (11/02/2026)

- Added .NET 10 support; libraries now target `net10.0` and `netstandard2.0`.
- Upgraded Cronos from 0.8.x to 0.13.0.
- Added deterministic schedule jitter through `SchedulerOptions.CronJitterSeed` and Cronos `H` expressions.
- Added previous-occurrence lookup through `SchedulerTaskWrapper.GetPreviousOccurrence`.
- Migrated tests to xUnit v3 and Microsoft Testing Platform; all tests pass.
- Added tests for `CronJitterSeed` binding/determinism, the missing-seed error path and `GetPreviousOccurrence`; made the scheduler timing tests condition-based instead of fixed sleeps.
- Updated ASP.NET Core, Worker Service, package, sample, migration, and README documentation.
- License expression changed to MIT (#56).
- Added CodeQL code scanning (#52).
- All package versions are centralized in `build/dependencies.props` and bumped to the latest stable.
- Versioning is driven by GitVersion (GitHubFlow) with no hard-coded version.
- Prerelease packages are now published to nuget.org; the separate prerelease feed is retired.
- Breaking: `RunStartupJobsAsync(this IWebHost)` is unavailable on `net10.0`; use `IHost`/`WebApplication`.
- Breaking: `net8.0` target removed (.NET 8 end of support); targets are `net10.0` and `netstandard2.0`.
- All dependencies updated to current supported versions, transitive included; NuGet audit is on.
- Added code coverage collection (Microsoft.Testing.Extensions.CodeCoverage) and a PR CI gate requiring ≥ 80% line coverage of the libraries; new tests cover the background queue, scheduler registration and startup-job error paths.
- Publishing to nuget.org uses NuGet Trusted Publishing (GitHub OIDC via NuGet/login); the long-lived NuGet API key secret is no longer used.

Version 3.2.0 (07/26/2024)

- removed obsolete methods
- fixed RunStartupJobsAsync

Version 3.1.0 (6/12/2022)

* `SchedulerBuilder.UnobservedTaskExceptionHandler` marked as `Obsolete`;

* Adds a function to create an event handler that handles unobserved task exceptions during the lifetime of the CRON job. Thanks to @stijnmoreels

```csharp
    builder.AddUnobservedTaskExceptionHandler(sp =>
    {
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("CronJobs");

        return
            (sender, args) =>
            {
                logger?.LogError(args.Exception?.Message);
                args.SetObserved();
            };
    });
```

Version 3.0.1

* Fixed issue with Scheduled jobs that are added on the fly to the execution engine issue #43
* Upgraded to the latest nuget packages

Version 3.0.0

* Removed ScheduledJob class
* Removed properties from IScheduledJob (CronSchedule, CronTimeZone, RunImmediately)
* Simplify registration for the jobs and options.
* Allow for the same job type to be registered with different cron schedule options.
* Jobs options are refreshed if the configuration provider notifies of the changes.

Version 2.1.0

* Introduced the ability to register schedule jobs at any point of time not only at the startup.
* Introduced the `SchedulerOptions` mechanism to update the options on configuration provider reload.

Version 1.1.2

* Resolved issue #22 "schedule executing twice per day instead of once"
* Resolved issue #23 "Updating CronScheduler with .NET Core Workers Template"

Version 1.0.9 (2019-02-18)

* Resolved issue #8 "Add Background Task Queue Functionality".
* Removed `HostedServiceBase` class in favor of built-in `BackgroundService` class.

Version 1.0.7 (2018-01-16)

* Resolved issue #5 "Add support for SourceLink", to make use of this feature in Visual Studio.NET please deselect `Enable Just My Code` and select `Enable Source Link support` as shown per this image:
![enable](img/source_link_enable.JPG)

* Resovled issue #6 "Add support for kdcllc Docker image". 

* Resolved issue #4 "Add support for seconds with Cron".

* Resolved issue #7 "Add support for async Statup.cs job".

```c#
   public string CronTimeZone { get; };

```

Version 1.0.5 (2018-03-12)
----------------------------
 * Resolved issue#1 "Add option to not run job on application start"
 * Resolved issue#2 "Add option to disable job"
 * Add new Extension method that allows adding of the depended jobs:
    ```c#
        services.AddScheduler(builder =>
        {
            // recommended to use TryAddSingleton
            builder.Services.TryAddSingleton<IScheduledJob, TorahQuoteJob>();
            builder.UnobservedTaskExceptionHandler = UnobservedHandler;
        });
    ```
 * Add functional tests.

Version 1.0.4
----------------------------
 * Intial design
