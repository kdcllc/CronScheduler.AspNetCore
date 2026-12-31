---
description: "Save CronScheduler schedules, edits and pause state in SQLite or any EF Core database, or in your own store."
---

# Saving schedules and pause state

By default job options come from configuration, and schedule edits and pause state are kept in memory. `appsettings.json` is never rewritten. An options store saves them, so they survive restarts and are shared by all instances that use the same database.

## What is stored

One row per job name: `CronSchedule`, `CronTimeZone`, `CronJitterSeed`, `RunImmediately`, `OverlapPolicy`, `UseScopePerRun`, `IsPaused` and a `Version`. Run history, startup job results and the extra properties of your options class are not stored.

The row applies to what the scheduler reads for jobs registered with `AddJob`. Options that you pass to `ISchedulerRegistration.AddOrUpdate` yourself are not read from the store.

## SQLite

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

## Any EF Core provider

```bash
dotnet add package CronScheduler.Storage.EntityFrameworkCore
dotnet add package Microsoft.EntityFrameworkCore.SqlServer
```

```csharp
builder.Services.AddScheduler(b =>
{
    b.AddJob<ReportJob, ReportJobOptions>();
    b.UseEntityFrameworkCoreStore(
        db => db.UseSqlServer(connectionString),
        o =>
        {
            o.PollInterval = TimeSpan.FromSeconds(10);
            o.TableName = "CronSchedulerJobs";
            o.Schema = "scheduler";
        });
});
```

| `CronSchedulerStoreOptions` | Default | Meaning |
|---|---|---|
| `PollInterval` | 30 seconds | How often changes made outside this instance are read. At least 1 second, or `Timeout.InfiniteTimeSpan` to turn polling off |
| `EnsureCreated` | `true` | The store's own context creates the missing database and table |
| `TableName` | `CronSchedulerJobs` | Table of the store's own context |
| `Schema` | none | Schema of that table. SQLite ignores it |

## Your own DbContext

If your application uses migrations, map the store's entity (`CronSchedulerJobEntity`) into your context:

```csharp
public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyCronSchedulerStore(tableName: "CronSchedulerJobs", schema: "scheduler");
    }
}
```

```csharp
builder.Services.AddDbContext<AppDbContext>(db => db.UseSqlServer(connectionString));

builder.Services.AddScheduler(b =>
{
    b.AddJob<ReportJob, ReportJobOptions>();
    b.UseEntityFrameworkCoreStore<AppDbContext>();
});
```

The store resolves the context in a new scope for every operation. It never creates tables for your context, and `EnsureCreated`, `TableName` and `Schema` have no effect; pass the table name and schema to `ApplyCronSchedulerStore`. Add a migration for the table.

## Seeding

When a job has no row, the store saves the options from configuration, if they are valid. After that the stored row wins: a later change in `appsettings.json` does not override it. Invalid configuration is never written, and startup validation fails as without a store.

## Changes and polling

An edit or pause made through the dashboard, MCP, `IScheduleEditor` or `ISchedulerControl` applies at once and is saved. Changes made by another instance or by hand are read at the next poll. A job that is paused in the store is paused when `IHost.StartAsync` returns. A job with `RunImmediately = true` that is paused before its immediate run has started, for example because it was stored as paused when the app restarted, runs at once when you resume it.

A schedule edit writes only the schedule and time zone, a pause or resume only the paused flag, so one does not overwrite the other.

Every write increases `Version`. A manual database edit must increment `Version`, otherwise running instances ignore it until they restart or a later write raises `Version`.

## Failures

| Problem | Behavior |
|---|---|
| A schedule edit cannot be saved | The result has `Succeeded` `false` and the error "The schedule could not be saved to the options store. See the application log." The job keeps its schedule |
| A pause or resume cannot be saved | It applies in memory and is logged. It wins over the stored value and is retried on every store change and at least every 30 seconds until saved |
| The store cannot be read at startup | Logged; the configured options are used and the read is retried at the next poll. With polling turned off it is not retried |
| A poll fails | Logged as a Warning; the last read rows are kept |
| A row is invalid (bad cron expression or unknown time zone) | Logged and left untouched; the job keeps its last valid options |
| A row is deleted while the app runs | A Warning is logged; the job keeps its last options and pause state |

## Reseed a job from configuration

1. Delete the job's row.
2. Restart **all** instances.

The row is seeded only at startup. An edit or pause made before the restart inserts the row again, and an instance that is still running may ignore the new row or apply it.

## Custom store

Implement `ISchedulerOptionsStore` and register it:

```csharp
builder.Services.AddScheduler(b =>
{
    b.AddJob<ReportJob, ReportJobOptions>();
    b.UseOptionsStore<MyOptionsStore>();
});
```

`UseOptionsStore` also takes a factory. The last registration wins.

| Member | Contract |
|---|---|
| `Get` | The row of a job, or `null`. Return a new instance |
| `GetOrAdd` | The row, or save the seed with `Version` 1 |
| `SaveSchedule` | Write `CronSchedule` and `CronTimeZone`, increase `Version`, return the whole row; when there is no row, insert the options with `Version` 1 |
| `SavePaused` | Write `IsPaused`, increase `Version`, return the whole row; when there is no row, insert the options with `Version` 1 |
| `GetChangeToken` | Fires when rows change outside this instance |

Rows are `StoredJobOptions`. `Get` and `GetOrAdd` should not throw; log the error and serve the seed.
