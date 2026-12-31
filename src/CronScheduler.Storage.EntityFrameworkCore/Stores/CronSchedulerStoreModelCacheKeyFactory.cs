using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace CronScheduler.Storage.EntityFrameworkCore.Stores;

/// <summary>
/// Caches one model per table and schema, not one per context type.
/// </summary>
internal sealed class CronSchedulerStoreModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime)
    {
        var store = context as CronSchedulerStoreDbContext;

        return (context.GetType(), store?.TableName, store?.Schema, designTime);
    }
}
