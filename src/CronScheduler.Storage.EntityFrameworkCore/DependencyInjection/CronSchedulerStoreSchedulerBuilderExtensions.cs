using System;

using CronScheduler.Extensions.Storage;
using CronScheduler.Storage.EntityFrameworkCore;
using CronScheduler.Storage.EntityFrameworkCore.Stores;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the Entity Framework Core options store.
/// </summary>
public static class CronSchedulerStoreSchedulerBuilderExtensions
{
    /// <summary>
    /// Saves job options, schedule edits and pause state with a context owned by the store.
    /// </summary>
    /// <param name="builder">The scheduler builder.</param>
    /// <param name="configureDbContext">Configures the provider and the connection of the context.</param>
    /// <param name="configure">Configures the store.</param>
    /// <returns>The service collection.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="builder"/> or <paramref name="configureDbContext"/> is null.
    /// </exception>
    public static IServiceCollection UseEntityFrameworkCoreStore(
        this SchedulerBuilder builder,
        Action<DbContextOptionsBuilder> configureDbContext,
        Action<CronSchedulerStoreOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configureDbContext);

        return Register(builder, configure, (sp, options) =>
        {
            var contextBuilder = new DbContextOptionsBuilder<CronSchedulerStoreDbContext>();
            contextBuilder.UseApplicationServiceProvider(sp);
            configureDbContext(contextBuilder);
            contextBuilder.ReplaceService<IModelCacheKeyFactory, CronSchedulerStoreModelCacheKeyFactory>();
            var contextOptions = contextBuilder.Options;

            return () =>
            {
                var context = new CronSchedulerStoreDbContext(contextOptions, options.TableName, options.Schema);

                return new StoreContextLease(context, context);
            };
        }, ownsContext: true);
    }

    /// <summary>
    /// Saves job options, schedule edits and pause state with the application's registered
    /// <typeparamref name="TContext"/>, which is resolved in a new scope for every operation.
    /// </summary>
    /// <typeparam name="TContext">
    /// The application context. Its model must call <c>ApplyCronSchedulerStore()</c>.
    /// </typeparam>
    /// <param name="builder">The scheduler builder.</param>
    /// <param name="configure">Configures the store.</param>
    /// <returns>The service collection.</returns>
    /// <remarks>
    /// The store never runs <c>EnsureCreated</c> on <typeparamref name="TContext"/>: the application creates
    /// the table, for example with its migrations. <see cref="CronSchedulerStoreOptions.EnsureCreated"/>,
    /// <see cref="CronSchedulerStoreOptions.TableName"/> and <see cref="CronSchedulerStoreOptions.Schema"/>
    /// have no effect.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is null.</exception>
    public static IServiceCollection UseEntityFrameworkCoreStore<TContext>(
        this SchedulerBuilder builder,
        Action<CronSchedulerStoreOptions>? configure = null)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(builder);

        return Register(builder, configure, (sp, _) =>
        {
            var scopes = sp.GetRequiredService<IServiceScopeFactory>();

            return () =>
            {
                var scope = scopes.CreateScope();

                try
                {
                    return new StoreContextLease(scope.ServiceProvider.GetRequiredService<TContext>(), scope);
                }
                catch
                {
                    scope.Dispose();
                    throw;
                }
            };
        }, ownsContext: false);
    }

    private static IServiceCollection Register(
        SchedulerBuilder builder,
        Action<CronSchedulerStoreOptions>? configure,
        Func<IServiceProvider, CronSchedulerStoreOptions, Func<StoreContextLease>> createContextFactory,
        bool ownsContext)
    {
        var services = builder.Services;
        var options = services.AddOptions<CronSchedulerStoreOptions>();

        if (configure != null)
        {
            options.Configure(configure);
        }

        services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IValidateOptions<CronSchedulerStoreOptions>, CronSchedulerStoreOptionsValidator>());
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, CronSchedulerStorePoller>(sp =>
            new CronSchedulerStorePoller(
                sp.GetRequiredService<ISchedulerOptionsStore>(),
                sp.GetRequiredService<TimeProvider>())));

        return builder.UseOptionsStore(sp =>
        {
            var value = sp.GetRequiredService<IOptions<CronSchedulerStoreOptions>>().Value;

            return new EntityFrameworkCoreSchedulerOptionsStore(
                createContextFactory(sp, value),
                ownsContext,
                value,
                sp.GetRequiredService<TimeProvider>(),
                sp.GetService<ILogger<EntityFrameworkCoreSchedulerOptionsStore>>()
                    ?? (ILogger)NullLogger<EntityFrameworkCoreSchedulerOptionsStore>.Instance);
        });
    }
}
