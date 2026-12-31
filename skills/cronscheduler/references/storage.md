# Options store

Saves job options, schedule edits and pause state. Without one, edits and pause state are in memory and `appsettings.json` is never rewritten. Run history is never stored.

## Registration

```csharp
using CronScheduler.Extensions.Scheduler;

builder.Services.AddScheduler(b =>
{
    b.AddJob<ReportJob, ReportJobOptions>();
    b.UseSqliteStore("Data Source=cronscheduler.db"); // package CronScheduler.Storage.Sqlite
});
```

Other databases, package `CronScheduler.Storage.EntityFrameworkCore`: `b.UseEntityFrameworkCoreStore(db => db.UseSqlServer(connectionString))`. Custom backend: implement `ISchedulerOptionsStore` (`CronScheduler.Extensions.Storage`) and call `b.UseOptionsStore<MyOptionsStore>()`.

## Defaults

`CronSchedulerStoreOptions`: `PollInterval` 30 seconds (at least 1 second, or `Timeout.InfiniteTimeSpan` to turn polling off), `EnsureCreated` `true`, `TableName` `CronSchedulerJobs`, `Schema` none.

## Own DbContext

Call `modelBuilder.ApplyCronSchedulerStore()` in `OnModelCreating`, register the context with `AddDbContext`, then `b.UseEntityFrameworkCoreStore<AppDbContext>()`. The store never creates tables for your context; add a migration.

## Seeding and polling

- A job with no row is seeded from valid configuration. Then the stored row wins over `appsettings.json`.
- Changes from other instances or manual edits are read at the next poll. A manual edit must increment `Version`.
- A job with `RunImmediately` `true` that is paused before its immediate run has started, for example stored as paused at restart, runs at once on resume.
- To reseed: delete the row, then restart all instances. An edit or pause before the restart inserts the row again, and a running instance may ignore that row or apply it.

## Failures

- Unsaved schedule edit: the `ScheduleUpdateResult` fails and the job is unchanged.
- Unsaved pause or resume: applied in memory, logged, retried at least every 30 seconds.
- Unreadable store or invalid row: logged; the job keeps its configured or last valid options. An invalid row is left untouched. A failed startup read is retried at the next poll; with polling off it is not retried.
