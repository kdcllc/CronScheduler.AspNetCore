using System;
using System.Collections.Generic;

namespace CronScheduler.Extensions.Monitoring;

/// <summary>
/// The result of validating or updating a schedule.
/// </summary>
public sealed class ScheduleUpdateResult
{
    /// <summary>
    /// Gets or sets a value indicating whether the operation succeeded.
    /// </summary>
    public bool Succeeded { get; set; }

    /// <summary>
    /// Gets or sets the error description, or <see langword="null"/> when there is none.
    /// </summary>
    public string? Error { get; set; }

    /// <summary>
    /// Gets or sets the id of the time zone that was validated against or applied,
    /// or <see langword="null"/> when the operation failed.
    /// </summary>
    public string? CronTimeZone { get; set; }

    /// <summary>
    /// Gets or sets the upcoming occurrences of the schedule. It is empty, never <see langword="null"/>, when there are none.
    /// For a jitter (<c>H</c>) expression, <see cref="IScheduleEditor.Validate"/> previews with seed <c>0</c>,
    /// and the real times depend on the job's <c>CronJitterSeed</c>.
    /// </summary>
    public IReadOnlyList<DateTimeOffset> NextOccurrences { get; set; } = Array.Empty<DateTimeOffset>();
}
