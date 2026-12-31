using System;
using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Monitoring;
using CronScheduler.Extensions.Scheduler;
using CronScheduler.Internal;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using ModelContextProtocol.Protocol;

namespace CronScheduler.Mcp.Internal;

/// <summary>
/// The tool methods. The services come from the request, and no exception reaches the transport.
/// </summary>
internal static class SchedulerTools
{
    private const int MaxCount = 100;
    private const string NameDescription = "Job name, as returned by list_jobs.";
    private const string CronDescription = "Cron expression with 5 fields, or 6 with seconds first.";
    private const string UpdateTimeZoneDescription = "IANA or Windows time zone id; omit to keep the job's current time zone.";
    private const string ValidateTimeZoneDescription = "IANA or Windows time zone id; omit for the server's local time zone.";
    private const string CountDescription = "Number of occurrences to return, from 1 to 100.";

    private static readonly Action<ILogger, string, Exception?> LogToolFailed = LoggerMessage.Define<string>(
        LogLevel.Error,
        new EventId(1, "McpToolFailed"),
        "The MCP tool {Tool} failed.");

    private static readonly Action<ILogger, string, Exception?> LogToolCancelled = LoggerMessage.Define<string>(
        LogLevel.Debug,
        new EventId(2, "McpToolCancelled"),
        "The MCP tool {Tool} was cancelled.");

    private static readonly Action<ILogger, string, Exception?> LogToolRefused = LoggerMessage.Define<string>(
        LogLevel.Warning,
        new EventId(3, "McpToolRefused"),
        "The MCP tool {Tool} refused an unauthorized call.");

    private static readonly Action<ILogger, Exception?> LogToolListFailed = LoggerMessage.Define(
        LogLevel.Error,
        new EventId(4, "McpToolListFailed"),
        "The authorization check of tools/list failed; the CronScheduler tools are not listed.");

    private static McpJsonContext Json => McpJsonContext.Default;

    public static CallToolResult ListJobs(IServiceProvider services)
    {
        return Run(services, "list_jobs", () => Result(Monitor(services).GetJobs(), Json.IReadOnlyListJobSnapshot));
    }

    public static CallToolResult GetJob(IServiceProvider services, [Description(NameDescription)] string name)
    {
        return WithJob(services, "get_job", name, job => Result(job, Json.JobSnapshot));
    }

    public static CallToolResult GetJobRuns(
        IServiceProvider services,
        [Description(NameDescription)] string name,
        [Description("Largest number of runs to return, at least 1. The default and the maximum are set by the server (20 unless configured).")]
        int? limit = null)
    {
        if (limit < 1)
        {
            return Error("limit must be at least 1.");
        }

        return WithJob(services, "get_job_runs", name, job =>
        {
            var maxRuns = services.GetRequiredService<IOptions<CronSchedulerMcpOptions>>().Value.MaxRuns;
            var take = Math.Min(limit ?? maxRuns, maxRuns);
            var runs = Monitor(services).GetRuns(job.Name);
            var page = new JobRunRecord[Math.Min(take, runs.Count)];

            for (var i = 0; i < page.Length; i++)
            {
                page[i] = runs[i];
            }

            return Result(page, Json.IReadOnlyListJobRunRecord);
        });
    }

    public static CallToolResult GetNextOccurrences(
        IServiceProvider services,
        [Description(NameDescription)] string name,
        [Description(CountDescription)] int count = 5)
    {
        if (count < 1 || count > MaxCount)
        {
            return CountOutOfRange();
        }

        return WithJob(
            services,
            "get_next_occurrences",
            name,
            job => Result(Monitor(services).GetNextOccurrences(job.Name, count), Json.IReadOnlyListDateTimeOffset));
    }

    public static CallToolResult ListStartupJobs(IServiceProvider services)
    {
        return Run(services, "list_startup_jobs", () => Result(Monitor(services).GetStartupJobs(), Json.IReadOnlyListStartupJobRecord));
    }

    public static CallToolResult ValidateSchedule(
        IServiceProvider services,
        [Description(CronDescription)] string cronSchedule,
        [Description(ValidateTimeZoneDescription)] string? cronTimeZone = null,
        [Description(CountDescription)] int count = 5)
    {
        if (count < 1 || count > MaxCount)
        {
            return CountOutOfRange();
        }

        return Run(
            services,
            "validate_schedule",
            () => Result(
                services.GetRequiredService<IScheduleEditor>().Validate(cronSchedule, cronTimeZone, count),
                Json.ScheduleUpdateResult));
    }

    public static async Task<CallToolResult> TriggerJob(
        IServiceProvider services,
        [Description(NameDescription)] string name,
        CancellationToken cancellationToken)
    {
        try
        {
            var job = Monitor(services).GetJob(name);

            if (job == null)
            {
                return UnknownJob(name);
            }

            var accepted = await services.GetRequiredService<ISchedulerControl>().TriggerAsync(job.Name, cancellationToken);

            return Result(new TriggerResult(accepted), Json.TriggerResult);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Cancelled(services, "trigger_job");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return Failed(services, "trigger_job", ex);
        }
    }

    public static CallToolResult PauseJob(IServiceProvider services, [Description(NameDescription)] string name)
    {
        return SetPaused(services, "pause_job", name, pause: true);
    }

    public static CallToolResult ResumeJob(IServiceProvider services, [Description(NameDescription)] string name)
    {
        return SetPaused(services, "resume_job", name, pause: false);
    }

    public static CallToolResult UpdateJobSchedule(
        IServiceProvider services,
        [Description(NameDescription)] string name,
        [Description(CronDescription)] string cronSchedule,
        [Description(UpdateTimeZoneDescription)] string? cronTimeZone = null)
    {
        return WithJob(services, "update_job_schedule", name, job =>
        {
            var result = services.GetRequiredService<IScheduleEditor>().UpdateSchedule(job.Name, cronSchedule, cronTimeZone);

            return result.Succeeded
                ? Result(result, Json.ScheduleUpdateResult)
                : Error(result.Error ?? "The schedule was not changed.");
        });
    }

    private static CallToolResult SetPaused(IServiceProvider services, string tool, string name, bool pause)
    {
        return WithJob(services, tool, name, job =>
        {
            var control = services.GetRequiredService<ISchedulerControl>();
            var found = pause ? control.Pause(job.Name) : control.Resume(job.Name);

            return found
                ? Result(new PauseResult(job.Name, control.IsPaused(job.Name)), Json.PauseResult)
                : Error($"Job '{job.Name}' is not scheduled, so it cannot be paused or resumed.");
        });
    }

    private static ISchedulerMonitor Monitor(IServiceProvider services)
    {
        return services.GetRequiredService<ISchedulerMonitor>();
    }

    private static CallToolResult WithJob(IServiceProvider services, string tool, string name, Func<JobSnapshot, CallToolResult> body)
    {
        return Run(services, tool, () =>
        {
            var job = Monitor(services).GetJob(name);

            return job == null ? UnknownJob(name) : body(job);
        });
    }

    private static CallToolResult Run(IServiceProvider services, string tool, Func<CallToolResult> body)
    {
        try
        {
            return body();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return Failed(services, tool, ex);
        }
    }

    // returns the error to answer with, or null to run the tool. Anything unexpected refuses the call.
    public static async Task<CallToolResult?> AuthorizeAsync(IServiceProvider? services, string tool, CancellationToken cancellationToken)
    {
        try
        {
            if (await IsAuthorizedAsync(services))
            {
                return null;
            }

            Log(services, LogToolRefused, tool, null);

            return Error(
                $"Not authorized to call {tool}. Secure the MCP endpoint with an authorization policy (RequireAuthorization) "
                + "or set CronSchedulerMcpOptions.AuthorizeToolCalls = false if you authorize it yourself.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Cancelled(services, tool);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return Failed(services, tool, ex);
        }
    }

    // whether the caller sees the guarded tools. Anything unexpected hides them.
    public static async Task<bool> CanListAsync(IServiceProvider? services, CancellationToken cancellationToken)
    {
        try
        {
            return await IsAuthorizedAsync(services);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Log(services, LogToolCancelled, "tools/list", null);

            return false;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var logger = Logger(services);

            if (logger != null)
            {
                LogToolListFailed(logger, ex);
            }

            return false;
        }
    }

    private static async Task<bool> IsAuthorizedAsync(IServiceProvider? services)
    {
        var context = services?.GetService<IHttpContextAccessor>()?.HttpContext;

        return context != null && await EndpointAuthorizationGuard.IsAuthorizedAsync(context);
    }

    private static CallToolResult Cancelled(IServiceProvider? services, string tool)
    {
        Log(services, LogToolCancelled, tool, null);

        return Error($"The tool '{tool}' was cancelled.");
    }

    // the exception is logged and not returned: it may carry details the caller must not see.
    private static CallToolResult Failed(IServiceProvider? services, string tool, Exception ex)
    {
        Log(services, LogToolFailed, tool, ex);

        return Error($"The tool '{tool}' failed. See the application log.");
    }

    private static void Log(IServiceProvider? services, Action<ILogger, string, Exception?> log, string tool, Exception? ex)
    {
        var logger = Logger(services);

        if (logger != null)
        {
            log(logger, tool, ex);
        }
    }

    private static ILogger? Logger(IServiceProvider? services)
    {
        return services?.GetService<ILoggerFactory>()?.CreateLogger("CronScheduler.Mcp");
    }

    private static CallToolResult UnknownJob(string name)
    {
        return Error($"Unknown job '{name}'. Call list_jobs to see job names.");
    }

    private static CallToolResult CountOutOfRange()
    {
        return Error("count must be from 1 to 100.");
    }

    private static CallToolResult Error(string message)
    {
        return new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = message }] };
    }

    private static CallToolResult Result<T>(T value, JsonTypeInfo<T> type)
    {
        return new CallToolResult { Content = [new TextContentBlock { Text = JsonSerializer.Serialize(value, type) }] };
    }
}
