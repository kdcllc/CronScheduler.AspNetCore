---
description: "Run fire-and-forget work items one at a time with the CronScheduler background queue hosted service."
---

# Background queue

The queue runs work items in a hosted service, one at a time.

```csharp
services.AddBackgroundQueuedService();
```

```csharp
using CronScheduler.Extensions.BackgroundTask;

public class MyService
{
    private readonly IBackgroundTaskQueue _queue;

    public MyService(IBackgroundTaskQueue queue) => _queue = queue;

    public void Run()
    {
        _queue.QueueBackgroundWorkItem(
            async token => await Task.Delay(TimeSpan.FromSeconds(10), token),
            "my-item",
            ex => Console.WriteLine(ex.Message));
    }
}
```

A failed item is logged and passed to the `onException` callback. The queue goes on.

## Wait on shutdown

```csharp
services.AddBackgroundQueuedService(
    applicationOnStopWaitForTasksToComplete: true,
    applicationOnStopTimeoutWait: TimeSpan.FromSeconds(10));
```

The host then waits for queued items when it stops. The host shutdown timeout (`HostOptions.ShutdownTimeout`) ends the wait. `applicationOnStopTimeoutWait` is only the logging interval.

## Your own queue

A queue you register as `IBackgroundTaskQueue` before `AddBackgroundQueuedService` is used. With the wait enabled, it should count its items with `BackgroundTaskContext.RegisterTask`. Without that, the count only goes down. A stop before any item finishes does not wait for queued items; it cancels the token of the running item and waits for it to exit, up to the shutdown timeout. After an item finishes, the count is negative and every stop waits the full shutdown timeout.
