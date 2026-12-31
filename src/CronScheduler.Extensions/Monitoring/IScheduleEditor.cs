using System;

namespace CronScheduler.Extensions.Monitoring;

/// <summary>
/// Validates and changes job schedules at runtime.
/// </summary>
/// <remarks>
/// Edits are kept in memory, and are lost on restart, unless an options store is registered with
/// <c>UseOptionsStore</c> (or <c>UseSqliteStore</c> / <c>UseEntityFrameworkCoreStore</c>), which saves them.
/// Without such a store an options reload of a job replaces the edit of that job.
/// For <see cref="Validate"/>, a <see langword="null"/> or empty time zone means the local time zone, as in
/// <see cref="Scheduler.SchedulerOptions.CronTimeZone"/>. For <see cref="UpdateSchedule"/>, a
/// <see langword="null"/>, empty or white-space time zone means keep the job's current time zone.
/// </remarks>
public interface IScheduleEditor
{
    /// <summary>
    /// Raised when the schedule of a job is changed.
    /// </summary>
    event EventHandler<ScheduleChangedEventArgs>? ScheduleChanged;

    /// <summary>
    /// Validates a schedule without applying it.
    /// </summary>
    /// <remarks>
    /// A <see langword="null"/>, empty or white-space <paramref name="cronSchedule"/> returns a failed result
    /// whose <see cref="ScheduleUpdateResult.Error"/> is <c>CronSchedule is empty.</c>
    /// </remarks>
    /// <param name="cronSchedule">The CRON schedule.</param>
    /// <param name="cronTimeZone">The time-zone id; <see langword="null"/> or empty means the local time zone.</param>
    /// <param name="previewCount">The number of occurrences to preview, from 1 to 100.</param>
    /// <returns>The result of the validation.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="previewCount"/> is outside 1 to 100.</exception>
    ScheduleUpdateResult Validate(string cronSchedule, string? cronTimeZone, int previewCount = 5);

    /// <summary>
    /// Changes the schedule of a job.
    /// </summary>
    /// <remarks>
    /// The change is kept in memory unless an options store is registered with <c>UseOptionsStore</c>
    /// (or <c>UseSqliteStore</c> / <c>UseEntityFrameworkCoreStore</c>), which saves it. When the save fails, nothing
    /// is changed and the <see cref="ScheduleUpdateResult.Error"/> is
    /// <c>The schedule could not be saved to the options store. See the application log.</c>
    /// An expression with jitter (<c>H</c>) is rejected for a job that has no
    /// <see cref="Scheduler.SchedulerOptions.CronJitterSeed"/>, although <see cref="Validate"/> accepts it.
    /// This method never throws for bad input; it returns a result with
    /// <see cref="ScheduleUpdateResult.Succeeded"/> set to <see langword="false"/> instead.
    /// An unknown job (including a <see langword="null"/> name) returns
    /// <c>Unknown job '&lt;name&gt;'.</c> as the <see cref="ScheduleUpdateResult.Error"/>.
    /// Invalid input returns the validation error and leaves the job unchanged.
    /// With an <see cref="Scheduler.ISchedulerRegistration"/> other than the built-in one, the <see cref="ScheduleUpdateResult.Error"/>
    /// says that the registration does not support live edits; this applies to a non-null unknown name as well.
    /// A <see langword="null"/>, empty or white-space <paramref name="cronTimeZone"/> means keep the job's current
    /// time zone: the expression is parsed and validated in that zone,
    /// <see cref="ScheduleChangedEventArgs.NewCronTimeZone"/> is its id and the next run time follows it.
    /// A non-empty id is looked up; an unknown id fails and leaves the job unchanged.
    /// On success <see cref="ScheduleUpdateResult.CronTimeZone"/> is the id of the applied zone.
    /// </remarks>
    /// <param name="jobName">The name of the job.</param>
    /// <param name="cronSchedule">The CRON schedule.</param>
    /// <param name="cronTimeZone">The time-zone id; <see langword="null"/>, empty or white-space keeps the job's current time zone.</param>
    /// <returns>The result of the update.</returns>
    ScheduleUpdateResult UpdateSchedule(string jobName, string cronSchedule, string? cronTimeZone);
}
