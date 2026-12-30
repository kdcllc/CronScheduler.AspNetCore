using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Scheduler;

namespace CronScheduler.UnitTest.TestJobs;

/// <summary>Records its runs; can be held open with <see cref="Block"/> or made to throw.</summary>
public sealed class ProbeJob : IScheduledJobWithContext
{
    private TaskCompletionSource _gate = Completed();
    private int _active;
    private int _runs;
    private int _max;

    public ProbeJob(string? name = null)
    {
        Name = name ?? "probe-" + Guid.NewGuid().ToString("N");
    }

    public string Name { get; }

    public Exception? Throw { get; set; }

    public int Runs => Volatile.Read(ref _runs);

    public int Active => Volatile.Read(ref _active);

    public int MaxConcurrent => Volatile.Read(ref _max);

    public ConcurrentQueue<JobExecutionContext> Contexts { get; } = new();

    public void Block()
    {
        _gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public void Release()
    {
        _gate.TrySetResult();
    }

    public Task ExecuteAsync(CancellationToken cancellationToken)
    {
        throw new InvalidOperationException("context overload expected");
    }

    public async Task ExecuteAsync(JobExecutionContext context, CancellationToken cancellationToken)
    {
        Contexts.Enqueue(context);
        var active = Interlocked.Increment(ref _active);
        InterlockedMax(ref _max, active);
        Interlocked.Increment(ref _runs);
        try
        {
            await _gate.Task;
            if (Throw != null)
            {
                throw Throw;
            }
        }
        finally
        {
            Interlocked.Decrement(ref _active);
        }
    }

    private static void InterlockedMax(ref int target, int value)
    {
        var current = Volatile.Read(ref target);
        while (value > current)
        {
            var observed = Interlocked.CompareExchange(ref target, value, current);
            if (observed == current)
            {
                return;
            }

            current = observed;
        }
    }

    private static TaskCompletionSource Completed()
    {
        var source = new TaskCompletionSource();
        source.SetResult();
        return source;
    }
}

public sealed class Dependency
{
}

/// <summary>What the DI-built jobs saw.</summary>
public sealed class Journal
{
    private int _disposed;

    public ConcurrentQueue<object> Jobs { get; } = new();

    public ConcurrentQueue<Dependency> Dependencies { get; } = new();

    public int Disposed => Volatile.Read(ref _disposed);

    public void MarkDisposed()
    {
        Interlocked.Increment(ref _disposed);
    }
}

public class ScopedJob(Dependency dependency, Journal journal) : IScheduledJob
{
    public string Name => nameof(ScopedJob);

    public Task ExecuteAsync(CancellationToken cancellationToken)
    {
        journal.Dependencies.Enqueue(dependency);
        journal.Jobs.Enqueue(this);
        return Task.CompletedTask;
    }
}

public sealed class AsyncDisposableJob(Journal journal) : IScheduledJob, IAsyncDisposable
{
    public string Name => nameof(AsyncDisposableJob);

    public Task ExecuteAsync(CancellationToken cancellationToken)
    {
        journal.Jobs.Enqueue(this);
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        journal.MarkDisposed();
        return default;
    }
}

public sealed class DisposableJob(Journal journal) : IScheduledJob, IDisposable
{
    public string Name => nameof(DisposableJob);

    public Task ExecuteAsync(CancellationToken cancellationToken)
    {
        journal.Jobs.Enqueue(this);
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        journal.MarkDisposed();
    }
}

/// <summary>Takes a constructor argument that DI cannot supply.</summary>
public sealed class ArgumentJob(string name, ConcurrentQueue<string> ran) : IScheduledJob
{
    public string Name => name;

    public Task ExecuteAsync(CancellationToken cancellationToken)
    {
        ran.Enqueue(name);
        return Task.CompletedTask;
    }
}

public sealed class BoundOptions : SchedulerOptions
{
    public string Text { get; set; } = string.Empty;
}

public sealed class BoundJob(Microsoft.Extensions.Options.IOptionsMonitor<BoundOptions> options, ConcurrentQueue<string> seen) : IScheduledJob
{
    public string Name => nameof(BoundJob);

    public Task ExecuteAsync(CancellationToken cancellationToken)
    {
        seen.Enqueue(options.Get(Name).Text);
        return Task.CompletedTask;
    }
}
