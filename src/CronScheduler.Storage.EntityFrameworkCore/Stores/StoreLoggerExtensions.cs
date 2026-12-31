using System;

using Microsoft.Extensions.Logging;

namespace CronScheduler.Storage.EntityFrameworkCore.Stores;

internal static partial class StoreLoggerExtensions
{
    [LoggerMessage(
        EventId = 201,
        EventName = "StoreLoadFailed",
        Level = LogLevel.Error,
        Message = "The options store could not be read. The configured options are used and the read is retried at the next poll.")]
    public static partial void StoreLoadFailed(this ILogger logger, Exception exception);

    [LoggerMessage(
        EventId = 202,
        EventName = "StoreSeedFailed",
        Level = LogLevel.Error,
        Message = "[Job][{jobName}] could not be added to the options store. The configured options are used.")]
    public static partial void StoreSeedFailed(this ILogger logger, string jobName, Exception exception);

    [LoggerMessage(
        EventId = 203,
        EventName = "StorePollFailed",
        Level = LogLevel.Warning,
        Message = "The options store could not be polled for changes. The last read rows are kept.")]
    public static partial void StorePollFailed(this ILogger logger, Exception exception);
}
