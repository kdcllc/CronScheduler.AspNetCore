using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.StartupInitializer;

using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using Xunit;

namespace CronScheduler.UnitTest;

public class StartupJobFuncTests
{
    [Fact]
    public async Task RunJobs()
    {
        var ran = new ConcurrentQueue<string>();
        using var host = Host.CreateDefaultBuilder()
            .ConfigureWebHostDefaults(builder => builder
                .UseStartup<TestStartup>()
                .ConfigureServices(services =>
                {
                    services.AddLogging();
                    services.AddSingleton(ran);
                    services.AddStartupJob<CompletingStartupJob>();
                }))
            .UseDefaultServiceProvider(options => options.ValidateScopes = false)
            .Build();

        await host.RunStartupJobsAsync(TestContext.Current.CancellationToken);
        await host.StopAsync(TestContext.Current.CancellationToken);

        Assert.Single(ran);
    }

    [Fact]
    public async Task RunDelegate()
    {
        async Task CompletedTask() => await Task.CompletedTask;

        var host = CreateHost(services => services.AddStartupJobInitializer(CompletedTask));

        await host.RunStartupJobsAsync(TestContext.Current.CancellationToken);

        host.Dispose();
    }

    private sealed class CompletingStartupJob(ConcurrentQueue<string> ran) : IStartupJob
    {
        public async Task ExecuteAsync(CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            ran.Enqueue(nameof(CompletingStartupJob));
        }
    }

    private static IHost CreateHost(Action<IServiceCollection> configureServices, bool validateScopes = false)
    {
        return Host.CreateDefaultBuilder()
            .ConfigureWebHostDefaults(builder => builder
                .UseStartup<TestStartup>()
                .ConfigureServices(configureServices))
            .UseDefaultServiceProvider(options => options.ValidateScopes = validateScopes)
            .Build();
    }
}
