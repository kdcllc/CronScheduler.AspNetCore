namespace CronScheduler.Mcp;

/// <summary>
/// Options of the CronScheduler MCP tools.
/// </summary>
public sealed class CronSchedulerMcpOptions
{
    /// <summary>
    /// Gets or sets a value indicating whether only the tools that read are registered.
    /// The default is <see langword="false"/>.
    /// </summary>
    public bool ReadOnly { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the <c>update_job_schedule</c> tool is registered.
    /// It has no effect when <see cref="ReadOnly"/> is <see langword="true"/>. The default is <see langword="false"/>.
    /// </summary>
    public bool AllowScheduleEdits { get; set; }

    /// <summary>
    /// Gets or sets the number of runs <c>get_job_runs</c> returns when no <c>limit</c> is given,
    /// and the largest number it returns. From 1 to 100; the default is 20.
    /// </summary>
    public int MaxRuns { get; set; } = 20;

    /// <summary>
    /// Gets or sets a value indicating whether every tool call is authorized against the policy of the current
    /// endpoint, or the fallback policy. A call without an HTTP request, as with the stdio transport, is refused.
    /// A caller that would be refused does not see the CronScheduler tools in <c>tools/list</c> either.
    /// Set it to <see langword="false"/> only when the application authorizes the callers itself.
    /// The default is <see langword="true"/>.
    /// </summary>
    public bool AuthorizeToolCalls { get; set; } = true;
}
