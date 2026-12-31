using System;

using Cronos;

using CronScheduler.Extensions.Monitoring;
using CronScheduler.Extensions.Scheduler;
using CronScheduler.Extensions.Storage;

using Microsoft.Extensions.Logging;

namespace CronScheduler.Extensions.Internal;

/// <summary>
/// The <see cref="IScheduleEditor"/> of the scheduler.
/// </summary>
internal sealed class ScheduleEditor : IScheduleEditor
{
    private const int PreviewCount = 5;
    private const string EmptySchedule = "CronSchedule is empty.";

    private readonly ISchedulerRegistration _registrations;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ScheduleEditor> _logger;

    private const string SaveFailed = "The schedule could not be saved to the options store. See the application log.";

    private readonly SchedulerControl? _control;
    private readonly SchedulerOptionsStoreState? _store;

    public ScheduleEditor(
        ISchedulerRegistration registrations,
        TimeProvider timeProvider,
        ILogger<ScheduleEditor> logger,
        SchedulerControl? control = null,
        SchedulerOptionsStoreState? store = null)
    {
        _control = control;
        _store = store;
        _registrations = registrations;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public event EventHandler<ScheduleChangedEventArgs>? ScheduleChanged;

    /// <summary>
    /// Test seam: runs after the input was read and before the edit enters the publish gate.
    /// </summary>
    internal Action? Rescheduling { get; set; }

    /// <summary>
    /// Test seam: runs after the edit is published and before the other columns of the saved row are applied.
    /// </summary>
    internal Action? Merging { get; set; }

    /// <summary>
    /// Validates a schedule. An expression with jitter (<c>H</c>) is parsed with seed <c>0</c>: the real times
    /// of its occurrences depend on the <see cref="SchedulerOptions.CronJitterSeed"/> of the job, and such an
    /// expression can only be applied to a job that has a seed.
    /// </summary>
    public ScheduleUpdateResult Validate(string cronSchedule, string? cronTimeZone, int previewCount = 5)
    {
        SchedulerMonitor.ThrowIfCountOutOfRange(previewCount, nameof(previewCount));

        if (!TryReadInput(cronSchedule, cronTimeZone, out var timeZone, out var failure))
        {
            return failure!;
        }

        CronExpression schedule;

        try
        {
            try
            {
                schedule = SchedulerRegistration.ParseSchedule(cronSchedule, null);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // Cronos rejects an H expression without a seed; other errors fail again here.
                schedule = SchedulerRegistration.ParseSchedule(cronSchedule, 0);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return Invalid(cronSchedule, ex);
        }

        return Preview(cronSchedule, schedule, timeZone!, previewCount);
    }

    /// <summary>
    /// Changes the schedule of a job. A <see langword="null"/> job name is an unknown job.
    /// </summary>
    public ScheduleUpdateResult UpdateSchedule(string jobName, string cronSchedule, string? cronTimeZone)
    {
        var registration = _registrations as SchedulerRegistration;

        if (jobName == null || (registration != null && !registration.RegisteredJobs.ContainsKey(jobName)))
        {
            return Unknown(jobName);
        }

        if (registration == null)
        {
            return Fail("The registered ISchedulerRegistration does not support schedule changes.");
        }

        if (string.IsNullOrWhiteSpace(cronSchedule))
        {
            return Fail(EmptySchedule);
        }

        TimeZoneInfo? timeZone = null;

        // an edit that names no zone keeps the zone of the job, which TryReschedule reads with the edit.
        if (!string.IsNullOrWhiteSpace(cronTimeZone)
            && !TryReadInput(cronSchedule, cronTimeZone, out timeZone, out var failure))
        {
            return failure!;
        }

        ScheduleUpdateResult? result = null;

        Rescheduling?.Invoke();

        StoredJobOptions? saved = null;
        SchedulerControl.WriteRecord? record = null;
        var saveFailed = false;

        // runs under the publish gate, so the store and the published schedule change in the same order.
        Func<JobDefinition, bool>? save = _store == null ? null : definition =>
        {
            try
            {
                var versionBeforeSave = _control?.GetAppliedScheduleVersion(jobName);

                saved = _store.Store.SaveSchedule(new StoredJobOptions
                {
                    JobName = jobName,
                    CronSchedule = definition.CronSchedule,
                    CronTimeZone = definition.CronTimeZone,
                    CronJitterSeed = definition.CronJitterSeed,
                    RunImmediately = definition.RunImmediately,
                    OverlapPolicy = definition.OverlapPolicy,
                    UseScopePerRun = definition.UseScopePerRun,
                    IsPaused = _control?.IsPaused(jobName) == true
                });

                // here, so concurrent edits are recorded in the order in which they are published.
                record = _control?.RecordWrite(jobName, saved, wroteSchedule: true, versionBeforeSave);

                return true;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _logger.ScheduleSaveFailed(jobName, ex);
                saveFailed = true;

                return false;
            }
        };

        var applied = registration.TryReschedule(
            jobName,
            cronSchedule,
            timeZone,
            (seed, zone) =>
            {
                try
                {
                    var schedule = SchedulerRegistration.ParseSchedule(cronSchedule, seed);
                    result = Preview(cronSchedule, schedule, zone, PreviewCount);

                    return result.Succeeded ? schedule : null;
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    result = Invalid(cronSchedule, ex);

                    return null;
                }
            },
            save,
            out var change);

        if (!applied)
        {
            if (saveFailed)
            {
                return Fail(SaveFailed);
            }

            if (change.NoFutureOccurrence)
            {
                return NoFutureOccurrence(cronSchedule);
            }

            // the job may have been removed since the first check.
            return change.Known && result?.Succeeded == false ? result : Unknown(jobName);
        }

        Merging?.Invoke();

        if (record != null)
        {
            _control!.ApplyWrite(jobName, saved!, wroteSchedule: true, record);
        }

        RaiseScheduleChanged(new ScheduleChangedEventArgs
        {
            JobName = jobName,
            OldCronSchedule = change.CronSchedule,
            NewCronSchedule = cronSchedule,
            OldCronTimeZone = change.TimeZone,
            NewCronTimeZone = change.NewTimeZone
        });

        return result!;
    }

    private static ScheduleUpdateResult Fail(string error)
    {
        return new ScheduleUpdateResult { Error = error };
    }

    private static ScheduleUpdateResult NoFutureOccurrence(string cronSchedule)
    {
        return Fail($"CronSchedule '{cronSchedule}' has no future occurrence.");
    }

    private static ScheduleUpdateResult Unknown(string? jobName)
    {
        return Fail($"Unknown job '{jobName}'.");
    }

    private static ScheduleUpdateResult Invalid(string cronSchedule, Exception ex)
    {
        return Fail($"CronSchedule '{cronSchedule}' is invalid: {ex.Message}");
    }

    private static bool TryReadInput(
        string cronSchedule,
        string? cronTimeZone,
        out TimeZoneInfo? timeZone,
        out ScheduleUpdateResult? failure)
    {
        timeZone = null;
        failure = null;

        if (string.IsNullOrWhiteSpace(cronSchedule))
        {
            failure = Fail(EmptySchedule);

            return false;
        }

        try
        {
            timeZone = SchedulerRegistration.FindTimeZone(cronTimeZone);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            failure = Fail($"Unknown CronTimeZone '{cronTimeZone}'.");

            return false;
        }

        return true;
    }

    private ScheduleUpdateResult Preview(string cronSchedule, CronExpression schedule, TimeZoneInfo timeZone, int count)
    {
        var occurrences = SchedulerMonitor.GetOccurrences(schedule, timeZone, _timeProvider.GetUtcNow(), count);

        return occurrences.Count == 0
            ? NoFutureOccurrence(cronSchedule)
            : new ScheduleUpdateResult { Succeeded = true, CronTimeZone = timeZone.Id, NextOccurrences = occurrences };
    }

    // called without any lock held.
    private void RaiseScheduleChanged(ScheduleChangedEventArgs args)
    {
        var handlers = ScheduleChanged;

        if (handlers == null)
        {
            return;
        }

        foreach (EventHandler<ScheduleChangedEventArgs> handler in handlers.GetInvocationList())
        {
            try
            {
                handler(this, args);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _logger.ScheduleChangedHandlerFailed(args.JobName, ex);
            }
        }
    }
}
