using System;

using CronScheduler.Storage.EntityFrameworkCore;

namespace Microsoft.EntityFrameworkCore;

/// <summary>
/// Maps the entity of the CronScheduler options store.
/// </summary>
public static class CronSchedulerModelBuilderExtensions
{
    /// <summary>
    /// Maps <see cref="CronSchedulerJobEntity"/>. Call it from <c>OnModelCreating</c> of an application
    /// <see cref="DbContext"/> that is used with <c>UseEntityFrameworkCoreStore&lt;TContext&gt;</c>.
    /// </summary>
    /// <param name="modelBuilder">The model builder.</param>
    /// <param name="tableName">The table name.</param>
    /// <param name="schema">The schema of the table; null is the provider's default.</param>
    /// <returns>The same model builder.</returns>
    public static ModelBuilder ApplyCronSchedulerStore(
        this ModelBuilder modelBuilder,
        string tableName = "CronSchedulerJobs",
        string? schema = null)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<CronSchedulerJobEntity>(entity =>
        {
            entity.ToTable(tableName, schema);
            entity.HasKey(e => e.JobName);
            entity.Property(e => e.JobName).IsRequired().HasMaxLength(256);
            entity.Property(e => e.CronSchedule).IsRequired().HasMaxLength(256);
            entity.Property(e => e.CronTimeZone).HasMaxLength(128);
            entity.Property(e => e.OverlapPolicy).HasConversion<string>().HasMaxLength(16);
            entity.Property(e => e.Version).IsConcurrencyToken();
        });

        return modelBuilder;
    }
}
