using System;

using Microsoft.EntityFrameworkCore;

namespace CronScheduler.Storage.EntityFrameworkCore.Stores;

/// <summary>
/// The context owned by the store.
/// </summary>
internal sealed class CronSchedulerStoreDbContext : DbContext
{
    public CronSchedulerStoreDbContext(DbContextOptions<CronSchedulerStoreDbContext> options, string tableName, string? schema)
        : base(options)
    {
        TableName = tableName;
        Schema = schema;
    }

    public string TableName { get; }

    public string? Schema { get; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyCronSchedulerStore(TableName, Schema);
    }
}
