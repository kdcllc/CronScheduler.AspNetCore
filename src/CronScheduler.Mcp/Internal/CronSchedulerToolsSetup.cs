using System;

using Microsoft.Extensions.Options;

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
        var tools = options.ToolCollection ??= new McpServerPrimitiveCollection<McpServerTool>();

        Add(
            tools,
            SchedulerTools.ListJobs,
            "list_jobs",
            "Lists every scheduled job: name, cron schedule, time zone, paused and running state, last run, next run time and failure counts. Call this first; the other tools take a job name from this list.",
            readOnly: true,
            destructive: false,
            idempotent: true);
        Add(
            tools,
            SchedulerTools.GetJob,
            "get_job",
            "Gets the current state of one job. Call get_job_runs next for its history.",
            readOnly: true,
            destructive: false,
            idempotent: true);
        Add(
            tools,
            SchedulerTools.GetJobRuns,
            "get_job_runs",
            "Gets the recent runs of a job, newest first, with status, start and end time, duration and error details. History is kept in memory since the application started.",
            readOnly: true,
            destructive: false,
            idempotent: true);
        Add(
            tools,
            SchedulerTools.GetNextOccurrences,
            "get_next_occurrences",
            "Gets the next times a job is due according to its schedule, as ISO 8601 date-times. A paused job does not run at these times.",
            readOnly: true,
            destructive: false,
            idempotent: true);
        Add(
            tools,
            SchedulerTools.ListStartupJobs,
            "list_startup_jobs",
            "Lists the one-time jobs that ran when the application started, with status, duration and error.",
            readOnly: true,
            destructive: false,
            idempotent: true);
        Add(
            tools,
            SchedulerTools.ValidateSchedule,
            "validate_schedule",
            "Checks a cron expression (5 fields, or 6 with seconds first) and returns its next occurrences. Changes nothing. 'succeeded' false carries the reason in 'error'.",
            readOnly: true,
            destructive: false,
            idempotent: true);

        if (settings.ReadOnly)
        {
            return;
        }

        Add(
            tools,
            SchedulerTools.TriggerJob,
            "trigger_job",
            "Starts a job now, in addition to its schedule. 'accepted' false means the run was not started, for example because the job is already running. Call get_job_runs to see the outcome.",
            readOnly: false,
            destructive: true,
            idempotent: false);
        Add(
            tools,
            SchedulerTools.PauseJob,
            "pause_job",
            "Stops scheduled runs of a job until resume_job is called. A run in progress is not canceled. The state is lost when the application restarts.",
            readOnly: false,
            destructive: false,
            idempotent: true);
        Add(
            tools,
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
            SchedulerTools.UpdateJobSchedule,
            "update_job_schedule",
            "Replaces the cron schedule of a job. The change is in memory and is lost when the application restarts. Call validate_schedule first.",
            readOnly: false,
            destructive: true,
            idempotent: true);
    }

    private static void Add(
        McpServerPrimitiveCollection<McpServerTool> tools,
        Delegate method,
        string name,
        string description,
        bool readOnly,
        bool destructive,
        bool idempotent)
    {
        tools.TryAdd(McpServerTool.Create(
            method,
            new McpServerToolCreateOptions
            {
                Name = name,
                Description = description,
                ReadOnly = readOnly,
                Destructive = destructive,
                Idempotent = idempotent,
                OpenWorld = false
            }));
    }
}
