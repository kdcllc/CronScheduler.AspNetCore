using System;

using CronScheduler.Storage.EntityFrameworkCore;

using Microsoft.EntityFrameworkCore;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the SQLite options store.
/// </summary>
public static class CronSchedulerSqliteStoreSchedulerBuilderExtensions
{
    /// <summary>
    /// Saves job options, schedule edits and pause state in a SQLite database. The minimal use is:
    /// <code>
    /// services.AddScheduler(b =>
    /// {
    ///     b.AddJob&lt;MyJob, MyJobOptions&gt;();
    ///     b.UseSqliteStore("Data Source=cronscheduler.db");
    /// });
    /// </code>
    /// The database file is created on first use.
    /// </summary>
    /// <param name="builder">The scheduler builder.</param>
    /// <param name="connectionString">The SQLite connection string.</param>
    /// <param name="configure">Configures the store.</param>
    /// <returns>The service collection.</returns>
    /// <remarks>
    /// The defaults are those of the Entity Framework Core store:
    /// <see cref="CronSchedulerStoreOptions.PollInterval"/> is 30 seconds,
    /// <see cref="CronSchedulerStoreOptions.EnsureCreated"/> is <see langword="true"/>,
    /// <see cref="CronSchedulerStoreOptions.TableName"/> is <c>CronSchedulerJobs</c> and
    /// <see cref="CronSchedulerStoreOptions.Schema"/> is null. SQLite has no schemas, so the provider
    /// ignores a <see cref="CronSchedulerStoreOptions.Schema"/> that is set.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="builder"/> or <paramref name="connectionString"/> is null.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="connectionString"/> is empty or white space.</exception>
    public static IServiceCollection UseSqliteStore(
        this SchedulerBuilder builder,
        string connectionString,
        Action<CronSchedulerStoreOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        return builder.UseEntityFrameworkCoreStore(db => db.UseSqlite(connectionString), configure);
    }
}
