using System;

using Microsoft.EntityFrameworkCore;

namespace CronScheduler.Storage.EntityFrameworkCore.Stores;

/// <summary>
/// A context for one operation; disposing it disposes <c>owner</c> (the context itself or its scope).
/// </summary>
internal sealed class StoreContextLease(DbContext context, IDisposable owner) : IDisposable
{
    public DbContext Context { get; } = context;

    public void Dispose()
    {
        owner.Dispose();
    }
}
