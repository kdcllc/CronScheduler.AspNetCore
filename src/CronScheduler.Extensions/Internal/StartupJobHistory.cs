using System;
using System.Collections.Generic;
using System.Linq;

using CronScheduler.Extensions.Monitoring;

namespace CronScheduler.Extensions.Internal;

/// <summary>
/// The in-memory results of the startup jobs, in execution order.
/// </summary>
internal sealed class StartupJobHistory
{
    private readonly List<StartupJobRecord> _records = new List<StartupJobRecord>();
    private readonly object _gate = new object();

    public StartupJobRecord Start(Type jobType, DateTimeOffset startTime)
    {
        var record = new StartupJobRecord
        {
            JobType = jobType.FullName ?? jobType.Name,
            StartTime = startTime,
            Status = JobRunStatus.Running
        };

        lock (_gate)
        {
            _records.Add(record);
        }

        return record;
    }

    public void Complete(StartupJobRecord record, TimeSpan duration, Exception? error)
    {
        lock (_gate)
        {
            record.Duration = duration;
            record.Status = error == null ? JobRunStatus.Succeeded : JobRunStatus.Failed;
            record.ErrorType = error?.GetType().FullName;
            record.ErrorMessage = error?.Message;
        }
    }

    public IReadOnlyList<StartupJobRecord> GetRecords()
    {
        lock (_gate)
        {
            return _records
                .Select(r => new StartupJobRecord
                {
                    JobType = r.JobType,
                    StartTime = r.StartTime,
                    Duration = r.Duration,
                    Status = r.Status,
                    ErrorType = r.ErrorType,
                    ErrorMessage = r.ErrorMessage
                })
                .ToArray();
        }
    }
}
