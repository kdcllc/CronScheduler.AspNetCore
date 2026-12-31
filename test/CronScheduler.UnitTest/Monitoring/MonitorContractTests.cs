using System;

using CronScheduler.Extensions.Monitoring;
using CronScheduler.Extensions.Scheduler;

using Xunit;

namespace CronScheduler.UnitTest.Monitoring;

public class MonitorContractTests
{
    [Fact]
    public void JobSnapshot_Defaults()
    {
        var snapshot = new JobSnapshot();

        Assert.Equal(string.Empty, snapshot.Name);
        Assert.Equal(string.Empty, snapshot.JobType);
        Assert.Equal(string.Empty, snapshot.CronSchedule);
        Assert.Equal(string.Empty, snapshot.CronTimeZone);
        Assert.Equal(OverlapPolicy.Skip, snapshot.OverlapPolicy);
        Assert.False(snapshot.RunImmediately);
        Assert.True(snapshot.UseScopePerRun);
        Assert.False(snapshot.IsPaused);
        Assert.False(snapshot.IsRunning);
        Assert.Equal(0, snapshot.ActiveRunCount);
        Assert.False(snapshot.HasPendingRun);
        Assert.Null(snapshot.LastRunTime);
        Assert.Null(snapshot.NextRunTime);
        Assert.Null(snapshot.LastRun);
        Assert.Equal(0, snapshot.ConsecutiveFailures);
        Assert.Equal(0L, snapshot.TotalRuns);
        Assert.Equal(0L, snapshot.TotalFailures);
        Assert.False(snapshot.ScheduleOverridden);
    }

    [Fact]
    public void JobRunRecord_Defaults()
    {
        var record = new JobRunRecord();

        Assert.Equal(string.Empty, record.RunId);
        Assert.Equal(string.Empty, record.JobName);
        Assert.Equal(JobTrigger.Cron, record.Trigger);
        Assert.Equal(default, record.ScheduledTime);
        Assert.Equal(default, record.StartTime);
        Assert.Null(record.EndTime);
        Assert.Null(record.Duration);
        Assert.Equal(JobRunStatus.Running, record.Status);
        Assert.Null(record.ErrorType);
        Assert.Null(record.ErrorMessage);
        Assert.Null(record.ErrorDetail);
    }

    [Fact]
    public void StartupJobRecord_Defaults()
    {
        var record = new StartupJobRecord();

        Assert.Equal(string.Empty, record.JobType);
        Assert.Equal(default, record.StartTime);
        Assert.Null(record.Duration);
        Assert.Equal(JobRunStatus.Running, record.Status);
        Assert.Null(record.ErrorType);
        Assert.Null(record.ErrorMessage);
    }

    [Fact]
    public void ScheduleChangedEventArgs_Defaults()
    {
        var args = new ScheduleChangedEventArgs();

        Assert.IsAssignableFrom<EventArgs>(args);
        Assert.Equal(string.Empty, args.JobName);
        Assert.Equal(string.Empty, args.OldCronSchedule);
        Assert.Equal(string.Empty, args.NewCronSchedule);
        Assert.Equal(string.Empty, args.OldCronTimeZone);
        Assert.Equal(string.Empty, args.NewCronTimeZone);
    }

    [Fact]
    public void ScheduleUpdateResult_Defaults()
    {
        var result = new ScheduleUpdateResult();

        Assert.False(result.Succeeded);
        Assert.Null(result.Error);
        Assert.NotNull(result.NextOccurrences);
        Assert.Empty(result.NextOccurrences);
        Assert.IsType<DateTimeOffset[]>(result.NextOccurrences);
    }

    [Fact]
    public void SchedulerMonitorOptions_Defaults()
    {
        var options = new SchedulerMonitorOptions();

        Assert.Equal(50, options.HistorySize);
        Assert.True(options.CaptureExceptionDetails);
        Assert.Equal(8192, options.MaxErrorDetailLength);
    }

    [Fact]
    public void CronSchedulerHealthCheckOptions_Defaults()
    {
        var options = new CronSchedulerHealthCheckOptions();

        Assert.Equal(1, options.DegradedFailureThreshold);
        Assert.Equal(3, options.UnhealthyFailureThreshold);
        Assert.True(options.IgnorePausedJobs);
        Assert.True(options.FailedStartupJobIsDegraded);
    }

    [Fact]
    public void JobRunStatus_Values_Are_In_Contract_Order()
    {
        Assert.Equal(
            new[] { JobRunStatus.Running, JobRunStatus.Succeeded, JobRunStatus.Failed, JobRunStatus.Canceled },
            Enum.GetValues<JobRunStatus>());
        Assert.Equal(0, (int)JobRunStatus.Running);
        Assert.Equal(1, (int)JobRunStatus.Succeeded);
        Assert.Equal(2, (int)JobRunStatus.Failed);
        Assert.Equal(3, (int)JobRunStatus.Canceled);
    }
}
