using System;

using Microsoft.Extensions.Primitives;

namespace CronScheduler.Extensions.Storage;

/// <summary>
/// Saves the options of scheduled jobs, one row per job name, including schedule edits and pause state.
/// </summary>
/// <remarks>
/// <para>
/// Versioning (optimistic concurrency): every write to a row (insert, <see cref="SaveSchedule"/>,
/// <see cref="SavePaused"/>, or an external edit) must increase its <see cref="StoredJobOptions.Version"/>.
/// A row edited by hand must increment <c>Version</c>, otherwise the store ignores the edit.
/// A store never replaces what it serves for a job with a row whose <c>Version</c> is not greater
/// than the one it already serves.
/// </para>
/// <para>
/// Invalid rows: the store does not validate rows. A stored row with an invalid cron expression or an unknown
/// time zone is left untouched in the store; the scheduler logs it and keeps the job's last valid options
/// (at startup: the configured options).
/// </para>
/// <para>
/// <see cref="Get"/> and <see cref="GetOrAdd"/> should not throw: a backend that cannot read logs the error
/// and serves the seed. When they do throw, the scheduler treats it like options that cannot be read.
/// </para>
/// </remarks>
public interface ISchedulerOptionsStore
{
    /// <summary>
    /// Gets the saved row of a job.
    /// </summary>
    /// <param name="jobName">The name of the job.</param>
    /// <returns>
    /// A new instance that the caller may change, or <see langword="null"/> when the store has no row for the job.
    /// </returns>
    StoredJobOptions? Get(string jobName);

    /// <summary>
    /// Gets the saved row of the job named by <paramref name="seed"/>, or saves the seed when there is none.
    /// </summary>
    /// <param name="seed">
    /// The options to save when the job has no row. The store saves them as given;
    /// the caller only passes a validated seed (the cron expression parses and the time zone exists).
    /// </param>
    /// <returns>
    /// The saved row when one exists; otherwise <paramref name="seed"/>, saved with <c>Version = 1</c>.
    /// A seed whose <see cref="StoredJobOptions.CronSchedule"/> is null, empty or white space
    /// is returned and not saved.
    /// </returns>
    StoredJobOptions GetOrAdd(StoredJobOptions seed);

    /// <summary>
    /// Saves a schedule edit. This is a field-level write: it updates only
    /// <see cref="StoredJobOptions.CronSchedule"/> and <see cref="StoredJobOptions.CronTimeZone"/> of the row of
    /// <see cref="StoredJobOptions.JobName"/> and increments its <see cref="StoredJobOptions.Version"/>.
    /// Every other column is left as stored, so a concurrent pause by this or another instance is kept.
    /// When no row exists, <paramref name="options"/> is inserted whole with <c>Version = 1</c>.
    /// </summary>
    /// <param name="options">The job name and the schedule to save.</param>
    /// <returns>
    /// The full row as stored after the write: every column (<c>JobName</c>, <c>CronSchedule</c>,
    /// <c>CronTimeZone</c>, <c>CronJitterSeed</c>, <c>RunImmediately</c>, <c>OverlapPolicy</c>,
    /// <c>UseScopePerRun</c>, <c>IsPaused</c>) and its new <c>Version</c>, so it carries changes that another
    /// instance made to the other columns; the caller applies them.
    /// </returns>
    /// <exception cref="Exception">The backend cannot save. The exception type depends on the backend.</exception>
    StoredJobOptions SaveSchedule(StoredJobOptions options);

    /// <summary>
    /// Saves the pause state. This is a field-level write: it updates only
    /// <see cref="StoredJobOptions.IsPaused"/> of the row of <see cref="StoredJobOptions.JobName"/> and increments
    /// its <see cref="StoredJobOptions.Version"/>. Other columns are left as stored, so a concurrent schedule
    /// edit is kept. When no row exists, <paramref name="options"/> is inserted whole with <c>Version = 1</c>.
    /// </summary>
    /// <param name="options">The job name and the pause state to save.</param>
    /// <returns>
    /// The full row as stored after the write: every column (<c>JobName</c>, <c>CronSchedule</c>,
    /// <c>CronTimeZone</c>, <c>CronJitterSeed</c>, <c>RunImmediately</c>, <c>OverlapPolicy</c>,
    /// <c>UseScopePerRun</c>, <c>IsPaused</c>) and its new <c>Version</c>, so it carries changes that another
    /// instance made to the other columns; the caller applies them.
    /// </returns>
    /// <exception cref="Exception">The backend cannot save. The exception type depends on the backend.</exception>
    StoredJobOptions SavePaused(StoredJobOptions options);

    /// <summary>
    /// Gets a token that fires when rows were changed outside this store instance, for example by another
    /// process. Writes made through this instance do not fire it.
    /// </summary>
    /// <returns>
    /// The change token. A store whose data never changes externally returns a token that never fires.
    /// </returns>
    IChangeToken GetChangeToken();
}
