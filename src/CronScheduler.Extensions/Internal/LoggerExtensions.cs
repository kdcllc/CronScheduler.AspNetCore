using System;

namespace Microsoft.Extensions.Logging;

internal static partial class LoggerExtensions
{
    [LoggerMessage(
        EventId = 101,
        EventName = "JobNotRunning",
        Level = LogLevel.Warning,
        Message = "[Job][{jobName}] does not have CRON: {cron}. Task will not run.")]
    public static partial void MissingCron(this ILogger logger, string jobName, string cron);

    [LoggerMessage(
        EventId = 102,
        EventName = "JobTimeZone",
        Level = LogLevel.Information,
        Message = "[Job][{jobName}] is running under time zone: {timeZone}")]
    public static partial void TimeZone(this ILogger logger, string jobName, string timeZone);

    public static void TimeZoneParseFailure(this ILogger logger, string jobName, string? cronTime, Exception ex)
    {
        logger.TimeZoneFailedParsing(jobName, cronTime, ex.Message);
    }

    [LoggerMessage(
        EventId = 104,
        EventName = "JobRunFailed",
        Level = LogLevel.Error,
        Message = "An unhandled exception has occurred while executing custom task: {jobName}. Run id: {runId}")]
    public static partial void JobRunFailed(this ILogger logger, string jobName, string runId, Exception exception);

    [LoggerMessage(
        EventId = 105,
        EventName = "JobRunSkipped",
        Level = LogLevel.Debug,
        Message = "[Job][{jobName}] is still running. The due occurrence is skipped.")]
    public static partial void JobRunSkipped(this ILogger logger, string jobName);

    [LoggerMessage(
        EventId = 106,
        EventName = "JobRunQueued",
        Level = LogLevel.Debug,
        Message = "[Job][{jobName}] is still running. One run is queued.")]
    public static partial void JobRunQueued(this ILogger logger, string jobName);

    [LoggerMessage(
        EventId = 107,
        EventName = "DuplicateJobRegistration",
        Level = LogLevel.Warning,
        Message = "[Job][{jobName}] is registered with AddJob and as an IScheduledJob service. The service registration will not run.")]
    public static partial void DuplicateJobRegistration(this ILogger logger, string jobName);

    [LoggerMessage(
        EventId = 108,
        EventName = "JobDisposeFailed",
        Level = LogLevel.Error,
        Message = "[Job][{jobName}] failed to dispose.")]
    public static partial void JobDisposeFailed(this ILogger logger, string jobName, Exception exception);

    [LoggerMessage(
        EventId = 109,
        EventName = "JobNoFutureOccurrence",
        Level = LogLevel.Error,
        Message = "[Job][{jobName}] CRON: {cron} has no future occurrence. Task will not run.")]
    public static partial void NoFutureOccurrence(this ILogger logger, string jobName, string cron);

    [LoggerMessage(
        EventId = 110,
        EventName = "JobScheduleReloadFailed",
        Level = LogLevel.Error,
        Message = "[Job][{jobName}] could not reload CRON: {cron}. The previous schedule is kept.")]
    public static partial void ScheduleReloadFailed(this ILogger logger, string jobName, string cron, Exception? exception);

    [LoggerMessage(
        EventId = 111,
        EventName = "ServiceStarting",
        Level = LogLevel.Debug,
        Message = "{ServiceName} is starting.")]
    public static partial void ServiceStarting(this ILogger logger, string serviceName);

    [LoggerMessage(
        EventId = 112,
        EventName = "ServiceStopping",
        Level = LogLevel.Debug,
        Message = "{ServiceName} is stopping.")]
    public static partial void ServiceStopping(this ILogger logger, string serviceName);

    [LoggerMessage(
        EventId = 113,
        EventName = "WorkItemExceptionHandlerFailed",
        Level = LogLevel.Error,
        Message = "{ServiceName} encountered error in the exception handler of {WorkItemName} task.")]
    public static partial void WorkItemExceptionHandlerFailed(this ILogger logger, string serviceName, string workItemName, Exception exception);

    [LoggerMessage(
        EventId = 114,
        EventName = "WorkItemFailed",
        Level = LogLevel.Error,
        Message = "{ServiceName} encountered error while executing {WorkItemName} task.")]
    public static partial void WorkItemFailed(this ILogger logger, string serviceName, string workItemName, Exception exception);

    [LoggerMessage(
        EventId = 115,
        EventName = "ServiceEntered",
        Level = LogLevel.Debug,
        Message = "{ServiceName} is entered {MethodName}.")]
    public static partial void ServiceEntered(this ILogger logger, string serviceName, string methodName);

    [LoggerMessage(
        EventId = 116,
        EventName = "StopWaitTimedOut",
        Level = LogLevel.Warning,
        Message = "{ServiceName} stopped waiting on shutdown timeout with {TaskCount} tasks not completed.")]
    public static partial void StopWaitTimedOut(this ILogger logger, string serviceName, int taskCount);

    [LoggerMessage(
        EventId = 117,
        EventName = "WaitingForTasks",
        Level = LogLevel.Debug,
        Message = "{ServiceName} is waiting: {Timespan} seconds for the number of tasks: {TaskCount} to complete.")]
    public static partial void WaitingForTasks(this ILogger logger, string serviceName, double timespan, int taskCount);

    [LoggerMessage(
        EventId = 118,
        EventName = "StartupJobsStarting",
        Level = LogLevel.Information,
        Message = "{name} start queuing {count} jobs")]
    public static partial void StartupJobsStarting(this ILogger logger, string name, int count);

    [LoggerMessage(
        EventId = 119,
        EventName = "StartupJobCompleted",
        Level = LogLevel.Information,
        Message = "{jobName} completed")]
    public static partial void StartupJobCompleted(this ILogger logger, Type jobName);

    [LoggerMessage(
        EventId = 120,
        EventName = "StartupJobFailed",
        Level = LogLevel.Error,
        Message = "{jobName} failed with the following message {message}")]
    public static partial void StartupJobFailed(this ILogger logger, Type jobName, string message);

    [LoggerMessage(
        EventId = 121,
        EventName = "StartupJobsCompleted",
        Level = LogLevel.Information,
        Message = "{name} completed queuing {count} jobs")]
    public static partial void StartupJobsCompleted(this ILogger logger, string name, int count);

    [LoggerMessage(
        EventId = 122,
        EventName = "StartupInitializationFailed",
        Level = LogLevel.Error,
        Message = "{name} initialization failed with {ex}")]
    public static partial void StartupInitializationFailed(this ILogger logger, string name, string ex);

    [LoggerMessage(
        EventId = 123,
        EventName = "ScheduleChangedHandlerFailed",
        Level = LogLevel.Error,
        Message = "[Job][{jobName}] a ScheduleChanged handler failed. The schedule change is applied.")]
    public static partial void ScheduleChangedHandlerFailed(this ILogger logger, string jobName, Exception exception);

    [LoggerMessage(
        EventId = 124,
        EventName = "JobRunCanceled",
        Level = LogLevel.Information,
        Message = "[Job][{jobName}] run was cancelled because the scheduler is stopping. Run id: {runId}")]
    public static partial void JobRunCanceled(this ILogger logger, string jobName, string runId);

    [LoggerMessage(
        EventId = 125,
        EventName = "StoreRowMissing",
        Level = LogLevel.Warning,
        Message = "Row for job '{jobName}' is missing from the options store; keeping the last options. It is reseeded at the next startup.")]
    public static partial void StoreRowMissing(this ILogger logger, string jobName);

    [LoggerMessage(
        EventId = 126,
        EventName = "StoredRowInvalid",
        Level = LogLevel.Warning,
        Message = "[Job][{jobName}] stored row version {version} is invalid (CRON: {cron}, time zone: {zone}). The last valid options are kept.")]
    public static partial void StoredRowInvalid(this ILogger logger, string jobName, long version, string? cron, string? zone);

    [LoggerMessage(
        EventId = 127,
        EventName = "StoreChangeFailed",
        Level = LogLevel.Error,
        Message = "[Job][{jobName}] a change of the options store could not be applied. The previous state is kept.")]
    public static partial void StoreChangeFailed(this ILogger logger, string jobName, Exception exception);

    [LoggerMessage(
        EventId = 128,
        EventName = "ScheduleSaveFailed",
        Level = LogLevel.Error,
        Message = "[Job][{jobName}] the schedule could not be saved to the options store. It is not changed.")]
    public static partial void ScheduleSaveFailed(this ILogger logger, string jobName, Exception exception);

    [LoggerMessage(
        EventId = 129,
        EventName = "PauseSaveFailed",
        Level = LogLevel.Error,
        Message = "[Job][{jobName}] the paused state could not be saved to the options store. It is kept in memory and the save is retried.")]
    public static partial void PauseSaveFailed(this ILogger logger, string jobName, Exception exception);

    [LoggerMessage(
        EventId = 130,
        EventName = "PauseSaveRetryFailed",
        Level = LogLevel.Warning,
        Message = "[Job][{jobName}] the retry to save the paused state failed.")]
    public static partial void PauseSaveRetryFailed(this ILogger logger, string jobName, Exception exception);

    [LoggerMessage(
        EventId = 131,
        EventName = "ScheduleReloadSuperseded",
        Level = LogLevel.Warning,
        Message = "[Job][{jobName}] the schedule changed during every read of the options store. The published schedule is kept until the next store change.")]
    public static partial void ScheduleReloadSuperseded(this ILogger logger, string jobName);

    [LoggerMessage(
        EventId = 103,
        EventName = "JobTimeZoneFailedParsing",
        Level = LogLevel.Error,
        Message = "[Job][{jobName}] tried parse {zone} but failed with {ex} running under local time zone")]
    private static partial void TimeZoneFailedParsing(this ILogger logger, string jobName, string? zone, string ex);
}
