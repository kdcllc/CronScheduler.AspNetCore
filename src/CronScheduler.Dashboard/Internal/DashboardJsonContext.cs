using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

using CronScheduler.Extensions.Monitoring;

namespace CronScheduler.Dashboard.Internal;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(IReadOnlyList<JobSnapshot>))]
[JsonSerializable(typeof(JobSnapshot))]
[JsonSerializable(typeof(IReadOnlyList<JobRunRecord>))]
[JsonSerializable(typeof(IReadOnlyList<DateTimeOffset>))]
[JsonSerializable(typeof(IReadOnlyList<StartupJobRecord>))]
[JsonSerializable(typeof(ScheduleUpdateResult))]
[JsonSerializable(typeof(ScheduleRequest))]
[JsonSerializable(typeof(ConfigResponse))]
[JsonSerializable(typeof(TriggerResponse))]
[JsonSerializable(typeof(ProblemResponse))]
internal sealed partial class DashboardJsonContext : JsonSerializerContext
{
}

internal sealed record ScheduleRequest(string? CronSchedule, string? CronTimeZone, int? Count);

internal sealed record ConfigResponse(
    string Title,
    bool ReadOnly,
    bool AllowScheduleEdits,
    int RefreshIntervalSeconds,
    string Version,
    bool CaptureExceptionDetails);

internal sealed record TriggerResponse(bool Accepted);

internal sealed record ProblemResponse(string Title, int Status, string Detail);
