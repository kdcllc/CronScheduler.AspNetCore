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
/// </summary>
internal sealed class SchedulerValidator : IHostedService
{
    private readonly ISchedulerRegistration _registrations;
    private readonly List<JobDescriptor> _descriptors;
    private readonly IServiceProvider _services;
    private readonly IOptionsMonitor<SchedulerOptions> _optionsMonitor;
    private readonly SchedulerValidationSettings _settings;
    private readonly ILogger<SchedulerValidator> _logger;

    public SchedulerValidator(
        ISchedulerRegistration registrations,
        IEnumerable<JobDescriptor> descriptors,
        IServiceProvider services,
        IOptionsMonitor<SchedulerOptions> optionsMonitor,
        SchedulerValidationSettings settings,
        ILogger<SchedulerValidator> logger)
    {
        _registrations = registrations ?? throw new ArgumentNullException(nameof(registrations));
        _descriptors = descriptors?.ToList() ?? throw new ArgumentNullException(nameof(descriptors));
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _optionsMonitor = optionsMonitor ?? throw new ArgumentNullException(nameof(optionsMonitor));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!_settings.Enabled)
        {
            return;
        }

        var failures = new List<string>();

        if (_registrations is SchedulerRegistration registration)
        {
            failures.AddRange(registration.ScheduleFailures.OrderBy(f => f.Key, StringComparer.Ordinal).SelectMany(f => f.Value));

            foreach (var job in registration.RegisteredJobs.ToArray())
            {
                if (job.Value is DescriptorJob)
                {
                    // the job may be re-added under another name, so its own name finds the descriptor.
                    ValidateName(job.Key, job.Value.Name, failures);

                    // the last descriptor of a name is the one that is scheduled.
                    var descriptor = _descriptors.Last(d => d.Name == job.Value.Name);

                    await ValidateDescriptorAsync(descriptor, failures).ConfigureAwait(false);
                }
                else
                {
                    ValidateName(job.Key, job.Value.Name, failures);
                }
            }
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

    // builds the job once in a throwaway scope to prove it can be constructed and to read its name.
    private async Task ValidateDescriptorAsync(JobDescriptor descriptor, List<string> failures)
    {
        var scope = _services.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        IScheduledJob? job = null;

        try
        {
            job = descriptor.Resolve(scope.ServiceProvider);

            ValidateName(descriptor.Name, job.Name, failures);
        }
        catch (Exception ex)
        {
            failures.Add($"job '{descriptor.Name}' cannot be constructed: {ex.Message}");
        }
        finally
        {
            try
            {
                // an unscoped factory may return a shared instance, which must stay usable.
                if (job != null && descriptor.Factory != null && UsesScopePerRun(descriptor.Name))
                {
                    await FactoryJobDisposer.DisposeJobAsync(job).ConfigureAwait(false);
                }

                await scope.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.JobDisposeFailed(descriptor.Name, ex);
            }
        }
    }

    private bool UsesScopePerRun(string jobName)
    {
        try
        {
            return _optionsMonitor.Get(jobName).UseScopePerRun;
        }
        catch (Exception)
        {
            // unreadable options are already a validation failure; do not dispose what may be shared.
            return false;
        }
    }
}
