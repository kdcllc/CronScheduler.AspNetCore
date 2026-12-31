using System;
using System.Linq;

using CronScheduler.Extensions.Scheduler;
using CronScheduler.Extensions.Storage;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;

using Xunit;

namespace CronScheduler.UnitTest.Storage;

/// <summary>The frozen public contract of the options store and its registration.</summary>
public class StoreContractTests
{
    [Fact]
    public void UseOptionsStore_Registers_The_Type_As_Singleton()
    {
        var services = new ServiceCollection();
        var builder = new SchedulerBuilder(services);

        var result = builder.UseOptionsStore<FirstStore>();

        Assert.Same(services, result);
        var descriptor = Assert.Single(services, d => d.ServiceType == typeof(ISchedulerOptionsStore));
        Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);
        using var provider = services.BuildServiceProvider();
        var store = Assert.IsType<FirstStore>(provider.GetRequiredService<ISchedulerOptionsStore>());
        Assert.Same(store, provider.GetRequiredService<ISchedulerOptionsStore>());
    }

    [Fact]
    public void UseOptionsStore_Factory_Resolves_The_Factory_Instance()
    {
        var services = new ServiceCollection();
        var expected = new FirstStore();

        var result = new SchedulerBuilder(services).UseOptionsStore(_ => expected);

        Assert.Same(services, result);
        var descriptor = Assert.Single(services, d => d.ServiceType == typeof(ISchedulerOptionsStore));
        Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);
        using var provider = services.BuildServiceProvider();
        Assert.Same(expected, provider.GetRequiredService<ISchedulerOptionsStore>());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void UseOptionsStore_Last_Call_Wins(bool firstIsFactory, bool secondIsFactory)
    {
        var services = new ServiceCollection();
        var builder = new SchedulerBuilder(services);

        if (firstIsFactory)
        {
            builder.UseOptionsStore(_ => new FirstStore());
        }
        else
        {
            builder.UseOptionsStore<FirstStore>();
        }

        if (secondIsFactory)
        {
            builder.UseOptionsStore(_ => new SecondStore());
        }
        else
        {
            builder.UseOptionsStore<SecondStore>();
        }

        Assert.Single(services, d => d.ServiceType == typeof(ISchedulerOptionsStore));
        using var provider = services.BuildServiceProvider();
        Assert.IsType<SecondStore>(Assert.Single(provider.GetServices<ISchedulerOptionsStore>()));
    }

    [Fact]
    public void UseOptionsStore_Null_Factory_Throws_And_Keeps_The_Registration()
    {
        var services = new ServiceCollection();
        var builder = new SchedulerBuilder(services);
        builder.UseOptionsStore<FirstStore>();

        var exception = Assert.Throws<ArgumentNullException>(
            () => builder.UseOptionsStore((Func<IServiceProvider, ISchedulerOptionsStore>)null!));

        Assert.Equal("factory", exception.ParamName);
        Assert.Single(services, d => d.ServiceType == typeof(ISchedulerOptionsStore));
    }

    [Fact]
    public void StoredJobOptions_Defaults_Match_SchedulerOptions()
    {
        var stored = new StoredJobOptions();
        var options = new SchedulerOptions();

        Assert.Equal(string.Empty, stored.JobName);
        Assert.Equal(string.Empty, stored.CronSchedule);
        Assert.Null(stored.CronTimeZone);
        Assert.Null(stored.CronJitterSeed);
        Assert.False(stored.RunImmediately);
        Assert.Equal(OverlapPolicy.Skip, stored.OverlapPolicy);
        Assert.True(stored.UseScopePerRun);
        Assert.False(stored.IsPaused);
        Assert.Equal(0L, stored.Version);

        Assert.Equal(options.CronSchedule, stored.CronSchedule);
        Assert.Equal(options.CronTimeZone, stored.CronTimeZone);
        Assert.Equal(options.CronJitterSeed, stored.CronJitterSeed);
        Assert.Equal(options.RunImmediately, stored.RunImmediately);
        Assert.Equal(options.OverlapPolicy, stored.OverlapPolicy);
        Assert.Equal(options.UseScopePerRun, stored.UseScopePerRun);
    }

    [Fact]
    public void ISchedulerOptionsStore_Has_Exactly_The_Frozen_Members()
    {
        var members = typeof(ISchedulerOptionsStore).GetMembers()
            .Select(m => m.ToString())
            .Order(StringComparer.Ordinal)
            .ToArray();

        const string Row = "CronScheduler.Extensions.Storage.StoredJobOptions";
        Assert.Equal(
            new[]
            {
                $"{Row} Get(System.String)",
                $"{Row} GetOrAdd({Row})",
                $"{Row} SavePaused({Row})",
                $"{Row} SaveSchedule({Row})",
                "Microsoft.Extensions.Primitives.IChangeToken GetChangeToken()"
            }.Order(StringComparer.Ordinal).ToArray(),
            members);
        Assert.Empty(typeof(ISchedulerOptionsStore).GetInterfaces());
    }

    private class FirstStore : ISchedulerOptionsStore
    {
        public StoredJobOptions? Get(string jobName)
        {
            return null;
        }

        public StoredJobOptions GetOrAdd(StoredJobOptions seed)
        {
            return seed;
        }

        public StoredJobOptions SaveSchedule(StoredJobOptions options)
        {
            return options;
        }

        public StoredJobOptions SavePaused(StoredJobOptions options)
        {
            return options;
        }

        public IChangeToken GetChangeToken()
        {
            return new CancellationChangeToken(default);
        }
    }

    private sealed class SecondStore : FirstStore
    {
    }
}
