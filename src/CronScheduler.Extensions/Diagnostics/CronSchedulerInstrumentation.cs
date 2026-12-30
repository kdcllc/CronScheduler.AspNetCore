using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Globalization;

using CronScheduler.Extensions.Scheduler;

namespace CronScheduler.Extensions.Diagnostics;

/// <summary>
/// The traces and metrics of the scheduler.
/// </summary>
internal static class CronSchedulerInstrumentation
{
    public const string OverlapReason = "overlap";
    public const string PausedReason = "paused";

    private const string JobRunActivityName = "cronscheduler.job.run";
    private const string StartupJobActivityName = "cronscheduler.startup_job.run";
    private const string ErrorTypeTag = "error.type";
    private const string SkipReasonTag = "reason";
    private const string RunIdTag = "cronscheduler.job.run_id";
    private const string ScheduledTimeTag = "cronscheduler.job.scheduled_time";

    private static readonly string? Version = typeof(CronSchedulerInstrumentation).Assembly.GetName().Version?.ToString();

    private static readonly ActivitySource Source = new ActivitySource(CronSchedulerDiagnostics.ActivitySourceName, Version);

    private static readonly Meter Meter = new Meter(CronSchedulerDiagnostics.MeterName, Version);

    private static readonly Histogram<double> JobDuration =
        Meter.CreateHistogram<double>(CronSchedulerDiagnostics.JobDuration, "s", "The duration of job runs.");

    private static readonly Histogram<double> JobStartDelay =
        Meter.CreateHistogram<double>(CronSchedulerDiagnostics.JobStartDelay, "s", "The delay between the scheduled and actual start of a run.");

    public static UpDownCounter<long> JobActive { get; } =
        Meter.CreateUpDownCounter<long>(CronSchedulerDiagnostics.JobActive, description: "The number of active job runs.");

    public static Counter<long> JobSkipped { get; } =
        Meter.CreateCounter<long>(CronSchedulerDiagnostics.JobSkipped, description: "The number of skipped job runs.");

    public static string GetTriggerValue(JobTrigger trigger)
    {
        return trigger switch
        {
            JobTrigger.Cron => "cron",
            JobTrigger.Immediate => "immediate",
            _ => "manual",
        };
    }

    public static Activity? StartJobRun(string jobName, string trigger, string runId, DateTimeOffset scheduledTime, ActivityContext parentContext)
    {
        // checked first, so the activity name is not built when nothing listens.
        if (!Source.HasListeners())
        {
            return null;
        }

        var activity = Source.StartActivity($"{JobRunActivityName} {jobName}", ActivityKind.Internal, parentContext);

        if (activity != null)
        {
            activity.SetTag(CronSchedulerDiagnostics.JobNameTag, jobName);
            activity.SetTag(CronSchedulerDiagnostics.JobTriggerTag, trigger);
            activity.SetTag(RunIdTag, runId);
            activity.SetTag(ScheduledTimeTag, scheduledTime.ToString("O", CultureInfo.InvariantCulture));
        }

        return activity;
    }

    public static Activity? StartStartupJobRun(Type jobType)
    {
        var activity = Source.StartActivity(StartupJobActivityName, ActivityKind.Internal);

        activity?.SetTag(CronSchedulerDiagnostics.JobNameTag, jobType.Name);

        return activity;
    }

    public static void SetError(Activity? activity, Exception exception)
    {
        if (activity == null)
        {
            return;
        }

        activity.SetStatus(ActivityStatusCode.Error, exception.Message);
        activity.SetTag(ErrorTypeTag, exception.GetType().FullName);
        activity.AddException(exception);
    }

    public static void AddActive(string jobName, long delta)
    {
        JobActive.Add(delta, Tag(CronSchedulerDiagnostics.JobNameTag, jobName));
    }

    public static void RecordStartDelay(string jobName, string trigger, TimeSpan delay)
    {
        if (JobStartDelay.Enabled)
        {
            JobStartDelay.Record(
                delay.TotalSeconds,
                Tag(CronSchedulerDiagnostics.JobNameTag, jobName),
                Tag(CronSchedulerDiagnostics.JobTriggerTag, trigger));
        }
    }

    public static void RecordDuration(string jobName, string trigger, TimeSpan duration, Exception? error)
    {
        if (!JobDuration.Enabled)
        {
            return;
        }

        var name = Tag(CronSchedulerDiagnostics.JobNameTag, jobName);
        var triggerTag = Tag(CronSchedulerDiagnostics.JobTriggerTag, trigger);

        if (error == null)
        {
            JobDuration.Record(duration.TotalSeconds, name, triggerTag);
        }
        else
        {
            JobDuration.Record(duration.TotalSeconds, name, triggerTag, Tag(ErrorTypeTag, error.GetType().FullName!));
        }
    }

    public static void RecordSkipped(string jobName, string reason)
    {
        if (JobSkipped.Enabled)
        {
            JobSkipped.Add(1, Tag(CronSchedulerDiagnostics.JobNameTag, jobName), Tag(SkipReasonTag, reason));
        }
    }

    private static KeyValuePair<string, object?> Tag(string key, string value)
    {
        return new KeyValuePair<string, object?>(key, value);
    }
}
