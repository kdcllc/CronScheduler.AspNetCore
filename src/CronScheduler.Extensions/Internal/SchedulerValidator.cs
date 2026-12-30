using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Scheduler;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CronScheduler.Extensions.Internal;

/// <summary>
/// Whether startup validation is enabled.
/// </summary>
internal sealed class SchedulerValidationSettings
{
    public SchedulerValidationSettings(bool enabled)
    {
        Enabled = enabled;
    }

    public bool Enabled { get; }
}

/// <summary>
/// Fails the host start with all job configuration errors. It is registered before the scheduler and does its
/// work in <see cref="StartAsync"/>, because an exception from a background loop does not stop the startup.
/// A host that starts services concurrently does not honor the order, so there the work is done earlier, in
/// <c>StartingAsync</c>.
/// </summary>
internal sealed class SchedulerValidator : IHostedService
#if NET8_0_OR_GREATER
    , IHostedLifecycleService
#endif
{
    private readonly ISchedulerRegistration _registrations;
    private readonly List<JobDescriptor> _descriptors;
    private readonly IServiceProvider _services;
    private readonly SchedulerValidationSettings _settings;
    private readonly ILogger<SchedulerValidator> _logger;
    private bool _validated;

    public SchedulerValidator(
        ISchedulerRegistration registrations,
        IEnumerable<JobDescriptor> descriptors,
        IServiceProvider services,
        SchedulerValidationSettings settings,
        ILogger<SchedulerValidator> logger)
    {
        _registrations = registrations ?? throw new ArgumentNullException(nameof(registrations));
        _descriptors = descriptors?.ToList() ?? throw new ArgumentNullException(nameof(descriptors));
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        return ValidateOnceAsync();
    }

#if NET8_0_OR_GREATER
    public Task StartingAsync(CancellationToken cancellationToken)
    {
        // on a sequential host validation stays in StartAsync, so the start order does not change.
        return StartsServicesConcurrently() ? ValidateOnceAsync() : Task.CompletedTask;
    }

    public Task StartedAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task StoppingAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task StoppedAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
#endif

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    private static void ValidateName(string registeredName, string jobName, List<string> failures)
    {
        if (!string.Equals(registeredName, jobName, StringComparison.Ordinal))
        {
            failures.Add($"job '{registeredName}': IScheduledJob.Name '{jobName}' differs from the registered name");
        }
    }

    private async Task ValidateOnceAsync()
    {
        if (!_settings.Enabled || _validated)
        {
            return;
        }

        _validated = true;

        var failures = new List<string>();

        if (_registrations is SchedulerRegistration registration)
        {
            failures.AddRange(registration.ScheduleFailures.OrderBy(f => f.Key, StringComparer.Ordinal).SelectMany(f => f.Value));

            // an alias shares the descriptor, which is built once.
            var built = new HashSet<string>(StringComparer.Ordinal);
            var unscoped = new List<DescriptorJob>();

            foreach (var job in registration.RegisteredJobs.ToArray())
            {
                if (job.Value is DescriptorJob descriptorJob)
                {
                    // the job may be re-added under another name, so its own name finds the descriptor.
                    ValidateName(job.Key, job.Value.Name, failures);

                    if (built.Add(job.Value.Name))
                    {
                        // the last descriptor of a name is the one that is scheduled.
                        var descriptor = _descriptors.Last(d => d.Name == job.Value.Name);

                        await ValidateDescriptorAsync(descriptor, descriptorJob, failures, unscoped).ConfigureAwait(false);
                    }
                }
                else
                {
                    ValidateName(job.Key, job.Value.Name, failures);
                }
            }

            // only after every factory ran, so the jobs are disposed before what the factories resolved.
            unscoped.ForEach(j => j.TrackRootInstance());
        }
        else
        {
            foreach (var job in _registrations.Jobs)
            {
                ValidateName(job.Key, job.Value.ScheduledJob.Name, failures);
            }
        }

        if (failures.Count > 0)
        {
            throw new OptionsValidationException(nameof(SchedulerOptions), typeof(SchedulerOptions), failures);
        }
    }

#if NET8_0_OR_GREATER
    // HostOptions is in Microsoft.Extensions.Hosting, which is not referenced; the constant type names are kept by trimming.
    private bool StartsServicesConcurrently()
    {
        var optionsType = Type.GetType("Microsoft.Extensions.Options.IOptions`1[[Microsoft.Extensions.Hosting.HostOptions, Microsoft.Extensions.Hosting]], Microsoft.Extensions.Options");

        if (optionsType == null || _services.GetService(optionsType) is not { } options)
        {
            return false;
        }

        var value = optionsType.GetProperty("Value")?.GetValue(options);

        return Type.GetType("Microsoft.Extensions.Hosting.HostOptions, Microsoft.Extensions.Hosting")
            ?.GetProperty("ServicesStartConcurrently")
            ?.GetValue(value) is true;
    }
#endif

    // builds the job once to prove it can be constructed and to read its name. An unscoped factory job is
    // built as the instance its runs use; any other job is built in a throwaway scope.
    private async Task ValidateDescriptorAsync(
        JobDescriptor descriptor,
        DescriptorJob descriptorJob,
        List<string> failures,
        List<DescriptorJob> unscoped)
    {
        var scope = _services.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        IScheduledJob? job = null;

        try
        {
            // the flag the runs use; an alias may have set it from options of another name.
            if (descriptor.Factory != null && !descriptorJob.UseScopePerRun)
            {
                unscoped.Add(descriptorJob);
                ValidateName(descriptor.Name, descriptorJob.BuildRootInstance().Name, failures);
            }
            else
            {
                job = descriptor.Resolve(scope.ServiceProvider);
                ValidateName(descriptor.Name, job.Name, failures);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            failures.Add($"job '{descriptor.Name}' cannot be constructed: {ex.Message}");
        }
        finally
        {
            try
            {
                if (job != null && descriptor.Factory != null)
                {
                    await FactoryJobDisposer.DisposeJobAsync(job).ConfigureAwait(false);
                }

                await scope.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _logger.JobDisposeFailed(descriptor.Name, ex);
            }
        }
    }
}
