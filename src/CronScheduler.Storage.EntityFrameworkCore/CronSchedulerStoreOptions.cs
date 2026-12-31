using System;
using System.Threading;

namespace CronScheduler.Storage.EntityFrameworkCore;

/// <summary>
/// The options of the Entity Framework Core options store.
/// </summary>
public class CronSchedulerStoreOptions
{
    /// <summary>
    /// Gets or sets how often the database is read for changes made outside this instance. The default is 30 seconds.
    /// It is at least 1 second, or <see cref="Timeout.InfiniteTimeSpan"/> to turn polling off.
    /// </summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets or sets whether the store-owned context creates the database and the table when they are missing.
    /// The default is <see langword="true"/>. It has no effect with an application <c>DbContext</c>.
    /// </summary>
    public bool EnsureCreated { get; set; } = true;

    /// <summary>
    /// Gets or sets the table name of the store-owned context. The default is <c>CronSchedulerJobs</c>.
    /// With an application <c>DbContext</c> pass the name to <c>ApplyCronSchedulerStore</c> instead.
    /// </summary>
    public string TableName { get; set; } = "CronSchedulerJobs";

    /// <summary>
    /// Gets or sets the schema of the table of the store-owned context; null is the provider's default.
    /// With an application <c>DbContext</c> pass the schema to <c>ApplyCronSchedulerStore</c> instead.
    /// </summary>
    public string? Schema { get; set; }
}
