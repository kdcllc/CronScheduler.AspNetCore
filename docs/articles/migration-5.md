---
description: "What changes when you upgrade CronScheduler to 5.x, including 5.1, 5.1.1 and 5.2."
---

# Migrating to 5.x

## 5.1.1 → 5.2.0

There is no breaking change. You can now [save schedules and pause state](storage.md) in a database. Without a store the scheduler behaves as before. With a store, the stored row wins over `appsettings.json` after it is seeded.

On your own `MapMcp` endpoint, `tools/list` no longer includes the CronScheduler tools for a caller who could not call them. With `AuthorizeToolCalls = false` they are listed for everyone.

## 5.1.0 → 5.1.1

### MCP tools authorize every call

The CronScheduler tools of the [MCP endpoint](mcp.md) now check the authorization policy of the current endpoint, or the fallback policy, on every call. `MapCronSchedulerMcp` behaves as before. An app that adds the tools to its own MCP server with `WithCronSchedulerTools` must protect that endpoint:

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

## 5.0 → 5.1

There is no breaking change. Existing code compiles and runs.

- `CronScheduler.Extensions` now depends on `Microsoft.Extensions.Diagnostics.HealthChecks`.
- A failed `AddOrUpdate` with a new job instance on a scheduled job no longer replaces the registered instance.
- The [dashboard](dashboard.md) (`CronScheduler.Dashboard`) and the [MCP endpoint](mcp.md) (`CronScheduler.Mcp`) are opt-in packages.
- A schedule changed through `IScheduleEditor`, the dashboard or MCP is kept in memory, for one process instance. A restart loses it, and an options reload of the job replaces it, unless an options store is configured (5.2). Without a store, subscribe to `ScheduleChanged` to persist it yourself. See [Monitoring](monitoring.md).

## 4.x → 5.0

`IScheduledJob` did not change, so existing jobs compile. Some defaults changed.

| Change | To keep the 4.x behavior or adapt |
| --- | --- |
| Overlapping runs are skipped | `OverlapPolicy = OverlapPolicy.Allow` |
| Each run gets its own DI scope | `UseScopePerRun = false` |
| The scheduler disposes factory results | a factory returning a container-owned singleton must set `UseScopePerRun = false` |
| Invalid jobs, including an empty `CronSchedule`, fail startup | `ValidateOnStart(false)` |
| Startup validation builds each job once | keep side effects out of constructors |
| Missed occurrences are not replayed | none |
| `RunImmediately` applies only once | call `ISchedulerControl.TriggerAsync` |
| `AddJob` no longer registers `IScheduledJob` | use `ISchedulerRegistration.Jobs` |
| Generic options overloads warn under AOT | use `AddJobWithBinding` |
| `Bet.Extensions.Options` was removed | add the package yourself if your app uses it |
| Background queue shutdown waits asynchronously | raise `HostOptions.ShutdownTimeout` if needed |
| A queue you register first is kept | remove it to use the built-in queue |

Read the full [Migration Guide](https://github.com/kdcllc/CronScheduler.AspNetCore/blob/master/Migration.md) before you upgrade.
