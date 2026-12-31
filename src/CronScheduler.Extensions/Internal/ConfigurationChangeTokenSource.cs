using System;
using System.Threading;

using CronScheduler.Extensions.Scheduler;
using CronScheduler.Extensions.Storage;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace CronScheduler.Extensions.Internal;

/// <summary>
/// Registration of named options that are reloaded when their configuration section changes.
/// </summary>
internal static class ConfigurationChangeTokenSourceExtensions
{
    /// <summary>
    /// Makes <see cref="IOptionsMonitor{TOptions}"/> raise OnChange for <paramref name="name"/>
    /// when the configuration section reloads.
    /// </summary>
    public static IServiceCollection AddConfigurationChangeTokenSource<TOptions>(
        this IServiceCollection services,
        string sectionName,
        string name)
    {
        return services.AddSingleton<IOptionsChangeTokenSource<TOptions>>(
            sp => new GuardedChangeTokenSource<TOptions>(
                name,
                sp.GetRequiredService<IConfiguration>().GetSection(sectionName),
                sp.GetService<ILogger<SchedulerRegistration>>()));
    }

    /// <summary>
    /// Binds the named <see cref="SchedulerOptions"/> to the section, then applies <paramref name="configure"/>.
    /// Not generic, so the configuration binding generator sees the concrete type.
    /// </summary>
    public static IServiceCollection AddSchedulerOptionsBinding(
        this IServiceCollection services,
        string sectionName,
        string name,
        Action<SchedulerOptions> configure)
    {
        services.AddOptions<SchedulerOptions>(name)
            .Configure<IConfiguration>((options, configuration) =>
            {
                configuration.Bind(sectionName, options);
                configure(options);
            });

        return services.AddConfigurationChangeTokenSource<SchedulerOptions>(sectionName, name);
    }
}

/// <summary>
/// A <see cref="ConfigurationChangeTokenSource{TOptions}"/> whose change callbacks do not throw.
/// <see cref="IOptionsMonitor{TOptions}"/> binds the options inside the callback, so a value that cannot be bound
/// is logged here, OnChange is not raised and the previous schedule stays.
/// </summary>
internal sealed class GuardedChangeTokenSource<TOptions> : IOptionsChangeTokenSource<TOptions>
{
    private readonly ConfigurationChangeTokenSource<TOptions> _source;
    private readonly IConfigurationSection _section;
    private readonly ILogger? _logger;

    public GuardedChangeTokenSource(string name, IConfigurationSection section, ILogger? logger)
    {
        _source = new ConfigurationChangeTokenSource<TOptions>(name, section);
        _section = section;
        _logger = logger;
        Name = name;
    }

    public string Name { get; }

    public IChangeToken GetChangeToken()
    {
        return new GuardedChangeToken(
            _source.GetChangeToken(),
            ex => _logger?.ScheduleReloadFailed(Name, _section["CronSchedule"] ?? string.Empty, ex));
    }
}

/// <summary>
/// The change token of the options store for one job, so a change of its row reloads the job's options.
/// </summary>
internal sealed class StoreChangeTokenSource : IOptionsChangeTokenSource<SchedulerOptions>
{
    private readonly ISchedulerOptionsStore? _store;
    private readonly ILogger? _logger;

    public StoreChangeTokenSource(string name, ISchedulerOptionsStore? store, ILogger? logger)
    {
        _store = store;
        _logger = logger;
        Name = name;
    }

    public string Name { get; }

    public IChangeToken GetChangeToken()
    {
        return new GuardedChangeToken(
            _store?.GetChangeToken() ?? new CancellationChangeToken(CancellationToken.None),
            ex => _logger?.ScheduleReloadFailed(Name, string.Empty, ex));
    }
}

/// <summary>
/// A change token whose callbacks do not throw.
/// </summary>
internal sealed class GuardedChangeToken : IChangeToken
{
    private readonly IChangeToken _token;
    private readonly Action<Exception> _onError;

    public GuardedChangeToken(IChangeToken token, Action<Exception> onError)
    {
        _token = token;
        _onError = onError;
    }

    public bool HasChanged => _token.HasChanged;

    public bool ActiveChangeCallbacks => _token.ActiveChangeCallbacks;

    public IDisposable RegisterChangeCallback(Action<object?> callback, object? state)
    {
        return _token.RegisterChangeCallback(
            s =>
            {
                try
                {
                    callback(s);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    _onError(ex);
                }
            },
            state);
    }
}
