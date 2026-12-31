using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.Extensions.Options;

using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace CronScheduler.Mcp.Internal;

/// <summary>
/// Adds the tools that the options allow to the MCP server.
/// </summary>
internal sealed class CronSchedulerToolsSetup : IConfigureOptions<McpServerOptions>
{
    private readonly IOptions<CronSchedulerMcpOptions> _options;

    public CronSchedulerToolsSetup(IOptions<CronSchedulerMcpOptions> options)
    {
        _options = options;
    }

    public void Configure(McpServerOptions options)
    {
        var settings = _options.Value;
        var authorize = settings.AuthorizeToolCalls;
        var tools = options.ToolCollection ??= new McpServerPrimitiveCollection<McpServerTool>();

        Add(
            tools,
            authorize,
            SchedulerTools.ListJobs,
            "list_jobs",
            "Lists every scheduled job: name, cron schedule, time zone, paused and running state, last run, next run time and failure counts. Call this first; the other tools take a job name from this list.",
            readOnly: true,
            destructive: false,
            idempotent: true);
        Add(
            tools,
            authorize,
            SchedulerTools.GetJob,
            "get_job",
            "Gets the current state of one job. Call get_job_runs next for its history.",
            readOnly: true,
            destructive: false,
            idempotent: true);
        Add(
            tools,
            authorize,
            SchedulerTools.GetJobRuns,
            "get_job_runs",
            "Gets the recent runs of a job, newest first, with status, start and end time, duration and error details. Durations are hh:mm:ss.fffffff. errorMessage and errorDetail can contain exception text and stack traces (errorDetail only when CaptureExceptionDetails is on). History is kept in memory since the application started.",
            readOnly: true,
            destructive: false,
            idempotent: true);
        Add(
            tools,
            authorize,
            SchedulerTools.GetNextOccurrences,
            "get_next_occurrences",
            "Gets the next times a job is due according to its schedule, as ISO 8601 date-times. A paused job does not run at these times.",
            readOnly: true,
            destructive: false,
            idempotent: true);
        Add(
            tools,
            authorize,
            SchedulerTools.ListStartupJobs,
            "list_startup_jobs",
            "Lists the one-time jobs that ran when the application started, with status, duration and error. Durations are hh:mm:ss.fffffff. errorMessage can contain exception text and stack traces; these records have no errorDetail (get_job_runs has it only when CaptureExceptionDetails is on).",
            readOnly: true,
            destructive: false,
            idempotent: true);
        Add(
            tools,
            authorize,
            SchedulerTools.ValidateSchedule,
            "validate_schedule",
            "Checks a cron expression (5 fields, or 6 with seconds first) and returns its next occurrences. Changes nothing. 'succeeded' false carries the reason in 'error'. To preview an edit, pass the job's cronTimeZone: an omitted zone means server local here, while update_job_schedule keeps the job's zone.",
            readOnly: true,
            destructive: false,
            idempotent: true);

        if (settings.ReadOnly)
        {
            return;
        }

        Add(
            tools,
            authorize,
            SchedulerTools.TriggerJob,
            "trigger_job",
            "Starts a job now, in addition to its schedule. 'accepted' false means the run was not started, for example because the job is already running. Call get_job_runs to see the outcome.",
            readOnly: false,
            destructive: true,
            idempotent: false);
        Add(
            tools,
            authorize,
            SchedulerTools.PauseJob,
            "pause_job",
            "Stops scheduled runs of a job until resume_job is called. A run in progress is not canceled. The paused state is saved when the application uses a persistent options store; otherwise it is lost when the application restarts.",
            readOnly: false,
            destructive: false,
            idempotent: true);
        Add(
            tools,
            authorize,
            SchedulerTools.ResumeJob,
            "resume_job",
            "Resumes the schedule of a paused job. Missed occurrences are not replayed.",
            readOnly: false,
            destructive: false,
            idempotent: true);

        if (!settings.AllowScheduleEdits)
        {
            return;
        }

        Add(
            tools,
            authorize,
            SchedulerTools.UpdateJobSchedule,
            "update_job_schedule",
            "Replaces the cron schedule of a job. The change is saved when the application uses a persistent options store; otherwise it is kept in memory and lost when the application restarts. Call validate_schedule first.",
            readOnly: false,
            destructive: true,
            idempotent: true);
    }

    // drops the guarded tools from tools/list for a caller that could not call them. Tools are matched by the
    // registered instance, so a tool of the application with the same name stays listed.
    public static McpRequestHandler<ListToolsRequestParams, ListToolsResult> FilterListTools(
        McpRequestHandler<ListToolsRequestParams, ListToolsResult> next)
    {
        return async (request, cancellationToken) =>
        {
            var result = await next(request, cancellationToken);
            var tools = request.Server.ServerOptions.ToolCollection;
            var guarded = result.Tools.Where(IsGuarded).ToList();

            if (guarded.Count > 0 && !await SchedulerTools.CanListAsync(request.Services, cancellationToken))
            {
                result.Tools = result.Tools.Except(guarded).ToList();
            }

            return result;

            bool IsGuarded(Tool listed)
            {
                return tools != null && tools.TryGetPrimitive(listed.Name, out var tool) && tool is AuthorizedTool;
            }
        };
    }

    private static void Add(
        McpServerPrimitiveCollection<McpServerTool> tools,
        bool authorize,
        Delegate method,
        string name,
        string description,
        bool readOnly,
        bool destructive,
        bool idempotent)
    {
        var tool = McpServerTool.Create(
            method,
            new McpServerToolCreateOptions
            {
                Name = name,
                Description = description,
                ReadOnly = readOnly,
                Destructive = destructive,
                Idempotent = idempotent,
                OpenWorld = false
            });

        tools.TryAdd(authorize ? new AuthorizedTool(tool) : tool);
    }

    // wraps the whole invocation, so nothing of the tool, argument binding included, runs for a refused caller.
    private sealed class AuthorizedTool : DelegatingMcpServerTool
    {
        public AuthorizedTool(McpServerTool tool)
            : base(tool)
        {
        }

        public override async ValueTask<CallToolResult> InvokeAsync(
            RequestContext<CallToolRequestParams> request,
            CancellationToken cancellationToken = default)
        {
            var refused = await SchedulerTools.AuthorizeAsync(request.Services, ProtocolTool.Name, cancellationToken);

            return refused ?? await base.InvokeAsync(request, cancellationToken);
        }
    }
}
