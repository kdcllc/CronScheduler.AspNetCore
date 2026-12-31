using System;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading.Tasks;

using CronScheduler.Extensions.Monitoring;
using CronScheduler.Extensions.Scheduler;
using CronScheduler.Internal;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CronScheduler.Dashboard.Internal;

/// <summary>
/// The dashboard endpoints. Each one is wrapped by the authorization guard.
/// </summary>
internal static class DashboardEndpoints
{
    internal const string MissingPolicyMessage =
        "CronScheduler dashboard requires authorization. Chain .RequireAuthorization(...) on MapCronSchedulerDashboard.";

    private const string CsrfHeader = "X-CronScheduler-Dashboard";
    private const string ContentSecurityPolicy =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'self'";

    private const int DefaultCount = 5;
    private const int MaxCount = 100;

    private static readonly string Version =
        typeof(DashboardEndpoints).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? string.Empty;

    private static DashboardJsonContext Json => DashboardJsonContext.Default;

    public static void Map(RouteGroupBuilder group)
    {
        // routing ignores the trailing slash, so this also serves the redirect of the bare pattern.
        group.MapGet("/", Ui(DashboardAssets.WriteIndexAsync));
        group.MapGet("/assets/{file}", Ui(DashboardAssets.WriteAssetAsync));

        group.MapGet("/api/config", Api(GetConfigAsync));
        group.MapGet("/api/jobs", Api(GetJobsAsync));
        group.MapGet("/api/jobs/{name}", Api(GetJobAsync));
        group.MapGet("/api/jobs/{name}/runs", Api(GetRunsAsync));
        group.MapGet("/api/jobs/{name}/occurrences", Api(GetOccurrencesAsync));
        group.MapGet("/api/startup-jobs", Api(GetStartupJobsAsync));
        group.MapPost("/api/jobs/{name}/trigger", Api(TriggerAsync));
        group.MapPost("/api/jobs/{name}/pause", Api(context => SetPausedAsync(context, pause: true)));
        group.MapPost("/api/jobs/{name}/resume", Api(context => SetPausedAsync(context, pause: false)));
        group.MapPost("/api/schedule/validate", Api(ValidateScheduleAsync));
        group.MapPut("/api/jobs/{name}/schedule", Api(UpdateScheduleAsync));

        // the name in the query reaches jobs that a path segment cannot address, such as ".." or "a\b".
        group.MapGet("/api/job", Api(ByQueryName(GetJobAsync)));
        group.MapGet("/api/job/runs", Api(ByQueryName(GetRunsAsync)));
        group.MapGet("/api/job/occurrences", Api(ByQueryName(GetOccurrencesAsync)));
        group.MapPost("/api/job/trigger", Api(ByQueryName(TriggerAsync)));
        group.MapPost("/api/job/pause", Api(ByQueryName(context => SetPausedAsync(context, pause: true))));
        group.MapPost("/api/job/resume", Api(ByQueryName(context => SetPausedAsync(context, pause: false))));
        group.MapPut("/api/job/schedule", Api(ByQueryName(UpdateScheduleAsync)));
    }

    private static RequestDelegate ByQueryName(RequestDelegate next)
    {
        return context => string.IsNullOrEmpty(context.Request.Query["name"].ToString())
            ? ProblemAsync(context, StatusCodes.Status400BadRequest, "The query parameter 'name' is required.")
            : next(context);
    }

    private static RequestDelegate Ui(RequestDelegate next)
    {
        return async context =>
        {
            var headers = context.Response.Headers;
            headers.ContentSecurityPolicy = ContentSecurityPolicy;
            headers.XContentTypeOptions = "nosniff";
            headers["Referrer-Policy"] = "no-referrer";

            if (await EndpointAuthorizationGuard.AuthorizeAsync(context, MissingPolicyMessage))
            {
                await next(context);
            }
        };
    }

    private static RequestDelegate Api(RequestDelegate next)
    {
        return async context =>
        {
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.XContentTypeOptions = "nosniff";

            if (!await EndpointAuthorizationGuard.AuthorizeAsync(context, MissingPolicyMessage))
            {
                return;
            }

            var method = context.Request.Method;

            // a cross-site form cannot set a custom header, and a cross-origin script needs a CORS preflight.
            if ((HttpMethods.IsPost(method) || HttpMethods.IsPut(method)) && context.Request.Headers[CsrfHeader] != "1")
            {
                await ProblemAsync(context, StatusCodes.Status400BadRequest, $"The request header '{CsrfHeader}: 1' is required.");

                return;
            }

            await next(context);
        };
    }

    private static CronSchedulerDashboardOptions Options(HttpContext context)
    {
        return context.RequestServices.GetRequiredService<IOptions<CronSchedulerDashboardOptions>>().Value;
    }

    private static ISchedulerMonitor Monitor(HttpContext context)
    {
        return context.RequestServices.GetRequiredService<ISchedulerMonitor>();
    }

    private static Task WriteAsync<T>(HttpContext context, T value, JsonTypeInfo<T> type, int status = StatusCodes.Status200OK)
    {
        context.Response.StatusCode = status;

        return context.Response.WriteAsJsonAsync(value, type, cancellationToken: context.RequestAborted);
    }

    private static Task ProblemAsync(HttpContext context, int status, string detail)
    {
        context.Response.StatusCode = status;

        return context.Response.WriteAsJsonAsync(
            new ProblemResponse("The request was rejected.", status, detail),
            Json.ProblemResponse,
            "application/problem+json",
            context.RequestAborted);
    }

    // returns the job named by the route or the query, or null after answering 404.
    private static JobSnapshot? FindJob(HttpContext context)
    {
        var routeName = context.Request.RouteValues["name"] as string;
        var monitor = Monitor(context);
        var job = monitor.GetJob(routeName ?? context.Request.Query["name"].ToString());

        // routing decodes the path except for an encoded slash.
        if (job == null && routeName?.Contains("%2F", StringComparison.OrdinalIgnoreCase) == true)
        {
            job = monitor.GetJob(routeName.Replace("%2F", "/", StringComparison.OrdinalIgnoreCase));
        }

        if (job == null)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
        }

        return job;
    }

    private static Task GetConfigAsync(HttpContext context)
    {
        var options = Options(context);
        var monitorOptions = context.RequestServices.GetRequiredService<IOptions<SchedulerMonitorOptions>>().Value;

        return WriteAsync(
            context,
            new ConfigResponse(
                options.Title,
                options.ReadOnly,
                options.AllowScheduleEdits,
                options.RefreshIntervalSeconds,
                Version,
                monitorOptions.CaptureExceptionDetails),
            Json.ConfigResponse);
    }

    private static Task GetJobsAsync(HttpContext context)
    {
        return WriteAsync(context, Monitor(context).GetJobs(), Json.IReadOnlyListJobSnapshot);
    }

    private static Task GetJobAsync(HttpContext context)
    {
        var job = FindJob(context);

        return job == null ? Task.CompletedTask : WriteAsync(context, job, Json.JobSnapshot);
    }

    private static Task GetRunsAsync(HttpContext context)
    {
        var job = FindJob(context);

        return job == null ? Task.CompletedTask : WriteAsync(context, Monitor(context).GetRuns(job.Name), Json.IReadOnlyListJobRunRecord);
    }

    private static Task GetOccurrencesAsync(HttpContext context)
    {
        var count = DefaultCount;
        var query = context.Request.Query["count"];

        if (query.Count > 0
            && (!int.TryParse(query.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out count) || count < 1 || count > MaxCount))
        {
            return ProblemAsync(context, StatusCodes.Status400BadRequest, "count must be from 1 to 100.");
        }

        var job = FindJob(context);

        return job == null
            ? Task.CompletedTask
            : WriteAsync(context, Monitor(context).GetNextOccurrences(job.Name, count), Json.IReadOnlyListDateTimeOffset);
    }

    private static Task GetStartupJobsAsync(HttpContext context)
    {
        return WriteAsync(context, Monitor(context).GetStartupJobs(), Json.IReadOnlyListStartupJobRecord);
    }

    private static async Task TriggerAsync(HttpContext context)
    {
        if (await RejectReadOnlyAsync(context))
        {
            return;
        }

        var job = FindJob(context);

        if (job == null)
        {
            return;
        }

        var accepted = await context.RequestServices.GetRequiredService<ISchedulerControl>()
            .TriggerAsync(job.Name, context.RequestAborted);

        await WriteAsync(context, new TriggerResponse(accepted), Json.TriggerResponse);
    }

    private static async Task SetPausedAsync(HttpContext context, bool pause)
    {
        if (await RejectReadOnlyAsync(context))
        {
            return;
        }

        var job = FindJob(context);

        if (job == null)
        {
            return;
        }

        var control = context.RequestServices.GetRequiredService<ISchedulerControl>();
        var found = pause ? control.Pause(job.Name) : control.Resume(job.Name);

        context.Response.StatusCode = found ? StatusCodes.Status204NoContent : StatusCodes.Status404NotFound;
    }

    private static async Task ValidateScheduleAsync(HttpContext context)
    {
        var request = await ReadScheduleAsync(context);
        var count = request?.Count ?? DefaultCount;

        if (request == null || count < 1 || count > MaxCount)
        {
            await ProblemAsync(context, StatusCodes.Status400BadRequest, "A JSON body with cronSchedule is required; count must be from 1 to 100.");

            return;
        }

        var result = context.RequestServices.GetRequiredService<IScheduleEditor>()
            .Validate(request.CronSchedule ?? string.Empty, request.CronTimeZone, count);

        await WriteAsync(context, result, Json.ScheduleUpdateResult);
    }

    private static async Task UpdateScheduleAsync(HttpContext context)
    {
        if (await RejectReadOnlyAsync(context))
        {
            return;
        }

        if (!Options(context).AllowScheduleEdits)
        {
            await ProblemAsync(context, StatusCodes.Status403Forbidden, "Schedule edits are disabled.");

            return;
        }

        if (!context.Request.HasJsonContentType())
        {
            await ProblemAsync(context, StatusCodes.Status415UnsupportedMediaType, "The body must be application/json.");

            return;
        }

        var job = FindJob(context);

        if (job == null)
        {
            return;
        }

        var request = await ReadScheduleAsync(context);

        if (request == null)
        {
            await ProblemAsync(context, StatusCodes.Status400BadRequest, "A JSON body with cronSchedule is required.");

            return;
        }

        var result = context.RequestServices.GetRequiredService<IScheduleEditor>()
            .UpdateSchedule(job.Name, request.CronSchedule ?? string.Empty, request.CronTimeZone);

        await WriteAsync(
            context,
            result,
            Json.ScheduleUpdateResult,
            result.Succeeded ? StatusCodes.Status200OK : StatusCodes.Status400BadRequest);
    }

    private static async Task<bool> RejectReadOnlyAsync(HttpContext context)
    {
        if (!Options(context).ReadOnly)
        {
            return false;
        }

        await ProblemAsync(context, StatusCodes.Status403Forbidden, "The dashboard is read-only.");

        return true;
    }

    // null for a missing or malformed body.
    private static async Task<ScheduleRequest?> ReadScheduleAsync(HttpContext context)
    {
        try
        {
            return await JsonSerializer.DeserializeAsync(context.Request.Body, Json.ScheduleRequest, context.RequestAborted);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
