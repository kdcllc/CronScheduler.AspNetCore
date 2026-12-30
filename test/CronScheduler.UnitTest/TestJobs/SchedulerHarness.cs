using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Scheduler;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

using Xunit;

namespace CronScheduler.UnitTest.TestJobs;

/// <summary>A fake clock that records the due time of every timer (the scheduler's sleeps).</summary>
public sealed class RecordingTime : FakeTimeProvider
{
    public RecordingTime()
        : base(new DateTimeOffset(2026, 1, 1, 0, 0, 30, TimeSpan.Zero))
    {
    }

    public ConcurrentQueue<TimeSpan> DueTimes { get; } = new();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, dueTime, period);
        DueTimes.Enqueue(dueTime);
        return timer;
    }
}

public sealed record LogEntry(LogLevel Level, string Message, Exception? Exception);

public sealed class LogSink : ILoggerProvider, ILogger
{
    private readonly ConcurrentQueue<LogEntry> _entries = new();

    public IReadOnlyList<LogEntry> Entries => _entries.ToArray();

    public ILogger CreateLogger(string categoryName)
    {
        return this;
    }

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        return null;
    }

    public bool IsEnabled(LogLevel logLevel)
    {
        return true;
    }

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        _entries.Enqueue(new LogEntry(logLevel, formatter(state, exception), exception));
    }

    public void Dispose()
    {
    }
}

public sealed class SchedulerHarness : IAsyncDisposable
{
    public const string EveryMinute = "* * * * *";

    private readonly List<IHostedService> _started = new();

    private SchedulerHarness()
    {
    }

    public RecordingTime Time { get; } = new();

    public LogSink Logs { get; } = new();

    public IConfigurationRoot Configuration { get; private set; } = null!;

    public ServiceProvider Services { get; private set; } = null!;

    public ISchedulerControl Control => Services.GetRequiredService<ISchedulerControl>();

    public ISchedulerRegistration Registration => Services.GetRequiredService<ISchedulerRegistration>();

    public static SchedulerHarness Create(
        Action<IServiceCollection> configure,
        Dictionary<string, string?>? settings = null,
        bool validateProvider = false)
    {
        var harness = new SchedulerHarness
        {
            Configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build()
        };

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(harness.Configuration);
        services.AddSingleton<TimeProvider>(harness.Time);
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Trace).AddProvider(harness.Logs));
        configure(services);
        harness.Services = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = validateProvider, ValidateScopes = validateProvider });

        return harness;
    }

    public static Action<SchedulerOptions> Cron(string cron = EveryMinute, Action<SchedulerOptions>? more = null)
    {
        return o =>
        {
            o.CronSchedule = cron;
            o.CronTimeZone = "UTC";
            more?.Invoke(o);
        };
    }

    /// <summary>Registers job instances directly as <see cref="IScheduledJob"/>.</summary>
    public static Action<IServiceCollection> Instance(IScheduledJob job, Action<SchedulerOptions>? options = null)
    {
        return services =>
        {
            services.AddScheduler();
            services.AddSingleton(job);
            services.Configure(job.Name, options ?? Cron());
        };
    }

    public static async Task UntilAsync(Func<bool> condition, string what = "condition")
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(8), $"Timed out waiting for {what}.");
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Lets the background loop finish its work before asserting that nothing happened.</summary>
    public static Task SettleAsync()
    {
        return Task.Delay(200, TestContext.Current.CancellationToken);
    }

    /// <summary>Advances the clock one second at a time until the condition holds.</summary>
    public async Task AdvanceUntilAsync(Func<bool> condition, string what = "condition")
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(8), $"Timed out waiting for {what}.");
            Time.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    public async Task StartAsync()
    {
        foreach (var service in Services.GetServices<IHostedService>())
        {
            await service.StartAsync(TestContext.Current.CancellationToken);
            _started.Add(service);
        }

        // the loop is asleep once it created its first timer.
        await UntilAsync(() => !Time.DueTimes.IsEmpty, "the scheduler loop to sleep");
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        foreach (var service in Enumerable.Reverse(_started))
        {
            await service.StopAsync(cancellationToken);
        }
    }

    public async ValueTask DisposeAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await StopAsync(timeout.Token);
        await Services.DisposeAsync();
    }
}
