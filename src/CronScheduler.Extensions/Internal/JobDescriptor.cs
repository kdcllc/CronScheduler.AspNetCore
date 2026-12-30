using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Scheduler;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CronScheduler.Extensions.Internal;

/// <summary>
/// The registration record of a job added through <c>AddJob</c>.
/// </summary>
internal sealed class JobDescriptor
{
    public JobDescriptor(
        string name,
        Type implementationType,
        Func<IServiceProvider, IScheduledJob>? factory = null)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        ImplementationType = implementationType ?? throw new ArgumentNullException(nameof(implementationType));
        Factory = factory;
    }

    public string Name { get; }

    public Type ImplementationType { get; }

    public Func<IServiceProvider, IScheduledJob>? Factory { get; }

    public IScheduledJob Resolve(IServiceProvider services)
    {
        return Factory != null
            ? Factory(services)
            : (IScheduledJob)services.GetRequiredService(ImplementationType);
    }
}

/// <summary>
/// The <see cref="IScheduledJob"/> scheduled for a <see cref="JobDescriptor"/>. It builds the real job
/// per run in a new scope, or once from the root provider when <see cref="UseScopePerRun"/> is off.
/// </summary>
internal sealed class DescriptorJob : IScheduledJob
{
    private readonly JobDescriptor _descriptor;
    private readonly IServiceProvider _root;
    private readonly object _gate = new object();
    private IScheduledJob? _rootInstance;

    public DescriptorJob(JobDescriptor descriptor, IServiceProvider root)
    {
        _descriptor = descriptor ?? throw new ArgumentNullException(nameof(descriptor));
        _root = root ?? throw new ArgumentNullException(nameof(root));
    }

    public string Name => _descriptor.Name;

    public bool UseScopePerRun { get; set; } = true;

    public Task ExecuteAsync(CancellationToken cancellationToken)
    {
        var now = (_root.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow();

        return ExecuteAsync(Name, Guid.NewGuid().ToString("N"), JobTrigger.Manual, now, now, cancellationToken);
    }

    public async Task ExecuteAsync(
        string jobName,
        string runId,
        JobTrigger trigger,
        DateTimeOffset scheduledTime,
        DateTimeOffset startTime,
        CancellationToken cancellationToken)
    {
        if (!UseScopePerRun)
        {
            var instance = GetRootInstance();

            await InvokeAsync(instance, _root, jobName, runId, trigger, scheduledTime, startTime, cancellationToken)
                .ConfigureAwait(false);

            return;
        }

        var scope = _root.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();

        try
        {
            var job = _descriptor.Resolve(scope.ServiceProvider);

            try
            {
                await InvokeAsync(job, scope.ServiceProvider, jobName, runId, trigger, scheduledTime, startTime, cancellationToken)
                    .ConfigureAwait(false);
            }
            finally
            {
                // type-registered jobs are disposed by the scope only; factory results are unknown to DI.
                if (_descriptor.Factory != null)
                {
                    await FactoryJobDisposer.DisposeJobAsync(job).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            await scope.DisposeAsync().ConfigureAwait(false);
        }
    }

    internal static Task InvokeAsync(
        IScheduledJob job,
        IServiceProvider services,
        string jobName,
        string runId,
        JobTrigger trigger,
        DateTimeOffset scheduledTime,
        DateTimeOffset startTime,
        CancellationToken cancellationToken)
    {
        if (job is IScheduledJobWithContext withContext)
        {
            var context = new JobExecutionContext(jobName, runId, trigger, scheduledTime, startTime, services);

            return withContext.ExecuteAsync(context, cancellationToken);
        }

        return job.ExecuteAsync(cancellationToken);
    }

    private IScheduledJob GetRootInstance()
    {
        // a failed construction is not cached, so the next run tries again.
        lock (_gate)
        {
            if (_rootInstance == null)
            {
                var instance = _descriptor.Resolve(_root);

                if (_descriptor.Factory != null)
                {
                    // resolved after the factory ran, so the job is disposed before what the factory resolved.
                    _root.GetRequiredService<FactoryJobDisposer>().Add(instance);
                }

                _rootInstance = instance;
            }

            return _rootInstance;
        }
    }
}

/// <summary>
/// Disposes the factory-built jobs cached by unscoped runs when the host's service provider is disposed.
/// </summary>
internal sealed class FactoryJobDisposer : IDisposable, IAsyncDisposable
{
    private readonly ILogger<FactoryJobDisposer> _logger;
    private readonly object _gate = new object();
    private readonly List<IScheduledJob> _jobs = new List<IScheduledJob>();
    private bool _disposed;

    public FactoryJobDisposer(ILogger<FactoryJobDisposer> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public static async ValueTask DisposeJobAsync(IScheduledJob job)
    {
        if (job is IAsyncDisposable asyncDisposable)
        {
            await asyncDisposable.DisposeAsync().ConfigureAwait(false);
        }
        else if (job is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }

    public void Add(IScheduledJob job)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(FactoryJobDisposer));
            }

            // a factory may return the same instance for several jobs.
            if (!_jobs.Any(j => ReferenceEquals(j, job)))
            {
                _jobs.Add(job);
            }
        }
    }

    public void Dispose()
    {
        foreach (var job in TakeAll())
        {
            try
            {
                if (job is IDisposable disposable)
                {
                    disposable.Dispose();
                }
                else
                {
                    // IAsyncDisposable only: a synchronous provider dispose must not throw, so wait here.
                    // Task.Run keeps the continuations off the caller's synchronization context.
                    Task.Run(() => DisposeJobAsync(job).AsTask()).GetAwaiter().GetResult();
                }
            }
            catch (Exception ex)
            {
                _logger.JobDisposeFailed(job.Name, ex);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var job in TakeAll())
        {
            try
            {
                await DisposeJobAsync(job).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.JobDisposeFailed(job.Name, ex);
            }
        }
    }

    private IScheduledJob[] TakeAll()
    {
        lock (_gate)
        {
            _disposed = true;

            var jobs = _jobs.ToArray();
            _jobs.Clear();

            return jobs;
        }
    }
}
