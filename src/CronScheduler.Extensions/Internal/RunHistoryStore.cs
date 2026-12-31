using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

using CronScheduler.Extensions.Monitoring;
using CronScheduler.Extensions.Scheduler;

using Microsoft.Extensions.Options;

namespace CronScheduler.Extensions.Internal;

/// <summary>
/// The bounded in-memory run history and run counters of each job.
/// </summary>
internal sealed class RunHistoryStore
{
    private readonly ConcurrentDictionary<string, JobHistory> _jobs = new ConcurrentDictionary<string, JobHistory>();
    private readonly SchedulerMonitorOptions _options;
    private readonly SchedulerRegistration? _registration;

    public RunHistoryStore(IOptions<SchedulerMonitorOptions> options, ISchedulerRegistration registrations)
    {
        _options = options.Value;
        _registration = registrations as SchedulerRegistration;

        if (_registration != null)
        {
            _registration.Removed += name => _jobs.TryRemove(name, out _);
        }
    }

    /// <summary>
    /// Adds a running record.
    /// </summary>
    public Run Start(string jobName, string runId, JobTrigger trigger, DateTimeOffset scheduledTime, DateTimeOffset startTime)
    {
        var history = _jobs.GetOrAdd(jobName, _ => new JobHistory());

        var record = new JobRunRecord
        {
            RunId = runId,
            JobName = jobName,
            Trigger = trigger,
            ScheduledTime = scheduledTime,
            StartTime = startTime,
            Status = JobRunStatus.Running
        };

        lock (history.Gate)
        {
            history.Records.AddLast(record);

            while (history.Records.Count > _options.HistorySize)
            {
                history.Records.RemoveFirst();
            }
        }

        // a job removed before this run started must not get its history back. Checked after the add:
        // a later Remove drops the history itself.
        if (_registration != null && !_registration.RegisteredJobs.ContainsKey(jobName))
        {
            _jobs.TryRemove(jobName, out _);
        }

        return new Run(history, record);
    }

    /// <summary>
    /// Completes a record and counts the run.
    /// </summary>
    public void Complete(Run run, DateTimeOffset endTime, TimeSpan duration, Exception? error, bool canceled)
    {
        var status = error == null ? JobRunStatus.Succeeded : canceled ? JobRunStatus.Canceled : JobRunStatus.Failed;
        string? message = null;
        string? detail = null;

        if (status == JobRunStatus.Failed)
        {
            message = Describe(() => error!.Message);

            if (_options.CaptureExceptionDetails)
            {
                detail = Describe(() => error!.ToString());

                if (detail?.Length > _options.MaxErrorDetailLength)
                {
                    detail = detail.Substring(0, _options.MaxErrorDetailLength);
                }
            }
        }

        var history = run.History;
        var record = run.Record;

        lock (history.Gate)
        {
            record.EndTime = endTime;
            record.Duration = duration;
            record.Status = status;
            record.ErrorType = status == JobRunStatus.Failed ? error!.GetType().FullName : null;
            record.ErrorMessage = message;
            record.ErrorDetail = detail;

            history.TotalRuns++;

            if (status == JobRunStatus.Failed)
            {
                history.TotalFailures++;
                history.ConsecutiveFailures++;
            }
            else if (status == JobRunStatus.Succeeded)
            {
                history.ConsecutiveFailures = 0;
            }

            // kept apart from the records, which newer running runs can push it out of.
            if (history.LastCompleted == null || record.StartTime >= history.LastCompleted.StartTime)
            {
                history.LastCompleted = record;
            }
        }
    }

    /// <summary>
    /// Gets copies of the records of a job, newest first.
    /// </summary>
    public IReadOnlyList<JobRunRecord> GetRuns(string jobName)
    {
        if (!_jobs.TryGetValue(jobName, out var history))
        {
            return Array.Empty<JobRunRecord>();
        }

        lock (history.Gate)
        {
            var runs = new List<JobRunRecord>(history.Records.Count);

            for (var node = history.Records.Last; node != null; node = node.Previous)
            {
                runs.Add(Copy(node.Value));
            }

            return runs;
        }
    }

    /// <summary>
    /// Copies the counters and the newest completed run of a job into its snapshot.
    /// </summary>
    public void Fill(JobSnapshot snapshot)
    {
        if (!_jobs.TryGetValue(snapshot.Name, out var history))
        {
            return;
        }

        lock (history.Gate)
        {
            snapshot.TotalRuns = history.TotalRuns;
            snapshot.TotalFailures = history.TotalFailures;
            snapshot.ConsecutiveFailures = history.ConsecutiveFailures;

            if (history.LastCompleted != null)
            {
                snapshot.LastRun = Copy(history.LastCompleted);
                snapshot.LastRunTime = history.LastCompleted.StartTime;
            }
        }
    }

    // an exception type of a job may throw from its own members; recording must not change the run.
    private static string? Describe(Func<string> read)
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }

    private static JobRunRecord Copy(JobRunRecord source)
    {
        return new JobRunRecord
        {
            RunId = source.RunId,
            JobName = source.JobName,
            Trigger = source.Trigger,
            ScheduledTime = source.ScheduledTime,
            StartTime = source.StartTime,
            EndTime = source.EndTime,
            Duration = source.Duration,
            Status = source.Status,
            ErrorType = source.ErrorType,
            ErrorMessage = source.ErrorMessage,
            ErrorDetail = source.ErrorDetail
        };
    }

    /// <summary>
    /// The history of one job; all members are guarded by <see cref="Gate"/>, which is never held while
    /// another lock is taken.
    /// </summary>
    internal sealed class JobHistory
    {
        public object Gate { get; } = new object();

        public LinkedList<JobRunRecord> Records { get; } = new LinkedList<JobRunRecord>();

        public JobRunRecord? LastCompleted { get; set; }

        public long TotalRuns { get; set; }

        public long TotalFailures { get; set; }

        public int ConsecutiveFailures { get; set; }
    }

    /// <summary>
    /// A started run.
    /// </summary>
    internal sealed class Run
    {
        public Run(JobHistory history, JobRunRecord record)
        {
            History = history;
            Record = record;
        }

        public JobHistory History { get; }

        public JobRunRecord Record { get; }
    }
}

/// <summary>
/// Validates the ranges of <see cref="SchedulerMonitorOptions"/>.
/// </summary>
internal sealed class SchedulerMonitorOptionsValidator : IValidateOptions<SchedulerMonitorOptions>
{
    public ValidateOptionsResult Validate(string? name, SchedulerMonitorOptions options)
    {
        var failures = new List<string>();

        if (options.HistorySize < 1 || options.HistorySize > 1000)
        {
            failures.Add("SchedulerMonitorOptions.HistorySize must be from 1 to 1000.");
        }

        if (options.MaxErrorDetailLength < 256 || options.MaxErrorDetailLength > 65536)
        {
            failures.Add("SchedulerMonitorOptions.MaxErrorDetailLength must be from 256 to 65536.");
        }

        return failures.Count > 0 ? ValidateOptionsResult.Fail(failures) : ValidateOptionsResult.Success;
    }
}
