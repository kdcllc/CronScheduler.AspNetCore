using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

using CronScheduler.Extensions.Monitoring;

namespace CronScheduler.Mcp.Internal;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(IReadOnlyList<JobSnapshot>))]
[JsonSerializable(typeof(JobSnapshot))]
[JsonSerializable(typeof(IReadOnlyList<JobRunRecord>))]
[JsonSerializable(typeof(IReadOnlyList<DateTimeOffset>))]
[JsonSerializable(typeof(IReadOnlyList<StartupJobRecord>))]
[JsonSerializable(typeof(ScheduleUpdateResult))]
[JsonSerializable(typeof(TriggerResult))]
[JsonSerializable(typeof(PauseResult))]
internal sealed partial class McpJsonContext : JsonSerializerContext
{
}

internal sealed record TriggerResult(bool Accepted);

internal sealed record PauseResult(string JobName, bool IsPaused);
