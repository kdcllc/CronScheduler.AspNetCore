using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;

using CronScheduler.Extensions.Internal;
using CronScheduler.Extensions.Scheduler;
using CronScheduler.Extensions.Storage;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Microsoft.Extensions.DependencyInjection
{
    public class SchedulerBuilder
    {
        internal const string ReflectionBindingMessage =
            "TJobOptions is bound from configuration with reflection. For trimming and Native AOT use SchedulerBuilder.AddJobWithBinding<TJob, TJobOptions> and supply the binding.";

        /// <summary>
        /// Initializes a new instance of the <see cref="SchedulerBuilder"/> class.
        /// </summary>
        /// <param name="services"></param>
        public SchedulerBuilder(IServiceCollection services)
        {
            Services = services ?? throw new ArgumentNullException(nameof(services));
        }

        /// <summary>
        /// The Service Collection <see cref="IServiceCollection"/> for the DI.
        /// </summary>
        public IServiceCollection Services { get; }

        internal Func<IServiceProvider, EventHandler<UnobservedTaskExceptionEventArgs>>? CreateUnobservedTaskExceptionHandler { get; private set; }

        /// <summary>
        /// Adds a function to create an event handler that handles unobserved task exceptions during the lifetime of the CRON job.
        /// </summary>
        /// <param name="createUnobservedTaskExceptionHandler">The function to create the event handler.</param>
        public IServiceCollection AddUnobservedTaskExceptionHandler(
            Func<IServiceProvider, EventHandler<UnobservedTaskExceptionEventArgs>> createUnobservedTaskExceptionHandler)
        {
            CreateUnobservedTaskExceptionHandler = createUnobservedTaskExceptionHandler;
            return Services;
        }

        /// <summary>
        /// Sets whether every registered job is validated when the host starts. Enabled when never called.
        /// </summary>
        /// <param name="enabled">Whether startup validation runs.</param>
        /// <returns></returns>
        /// <remarks>
        /// When enabled, host start fails with one exception that lists all invalid jobs: empty or unparsable
        /// <see cref="SchedulerOptions.CronSchedule"/>, <c>H</c> without <see cref="SchedulerOptions.CronJitterSeed"/>,
        /// no future occurrence, unknown <see cref="SchedulerOptions.CronTimeZone"/>, a job name that differs
        /// from the registered name, or a job that cannot be constructed.
        /// Each job added with <c>AddJob</c> is constructed once during validation.
        /// </remarks>
        public IServiceCollection ValidateOnStart(bool enabled = true)
        {
            Services.Replace(ServiceDescriptor.Singleton(new SchedulerValidationSettings(enabled)));

            return Services;
        }

        /// <summary>
        /// Registers <typeparamref name="TStore"/> as the singleton <see cref="ISchedulerOptionsStore"/>.
        /// It replaces any store registered earlier; the last call wins.
        /// </summary>
        /// <typeparam name="TStore">The type of the store.</typeparam>
        /// <returns></returns>
        public IServiceCollection UseOptionsStore<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TStore>()
            where TStore : class, ISchedulerOptionsStore
        {
            Services.RemoveAll<ISchedulerOptionsStore>();
            Services.AddSingleton<ISchedulerOptionsStore, TStore>();

            return Services;
        }

        /// <summary>
        /// Registers the store that <paramref name="factory"/> creates as the singleton <see cref="ISchedulerOptionsStore"/>.
        /// It replaces any store registered earlier; the last call wins.
        /// </summary>
        /// <param name="factory">The factory that creates the store.</param>
        /// <returns></returns>
        /// <exception cref="ArgumentNullException"><paramref name="factory"/> is null.</exception>
        public IServiceCollection UseOptionsStore(Func<IServiceProvider, ISchedulerOptionsStore> factory)
        {
            if (factory is null)
            {
                throw new ArgumentNullException(nameof(factory));
            }

            Services.RemoveAll<ISchedulerOptionsStore>();
            Services.AddSingleton(factory);

            return Services;
        }

        /// <summary>
        /// Add Custom Scheduler <see cref="IScheduledJob"/> Job with the Default <see cref="SchedulerOptions"/> options type.
        /// The options are accessible based on the job name that is being specified.
        /// </summary>
        /// <typeparam name="TJob">The type of the job.</typeparam>
        /// <param name="sectionName">The section name for the job configurations. The default value is SchedulerJobs.</param>
        /// <param name="jobName">The name of the job.</param>
        /// <param name="configure">
        /// The action to configure custom options.
        /// This will override the what is in <see cref="IConfiguration"/> providers.
        /// </param>
        /// <returns></returns>
        /// <remarks>
        /// By default each run resolves a new <typeparamref name="TJob"/> in its own dependency injection scope
        /// (<see cref="SchedulerOptions.UseScopePerRun"/>). The job is not registered as an <see cref="IScheduledJob"/> service.
        /// </remarks>
        public IServiceCollection AddJob<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TJob>(
            string sectionName = "SchedulerJobs",
            string? jobName = default,
            Action<SchedulerOptions>? configure = default)
            where TJob : class, IScheduledJob
        {
            AddJobDescriptor<TJob>(jobName ?? typeof(TJob).Name);

            AddJobOptions<TJob>(sectionName, jobName, configure);

            return Services;
        }

        /// <summary>
        /// Add Custom Scheduler <see cref="IScheduledJob"/> Job with factory registration and the Default <see cref="SchedulerOptions"/> options type.
        /// The options are accessible based on the job name that is being specified.
        /// </summary>
        /// <typeparam name="TJob">The type of the job.</typeparam>
        /// <param name="factory">The factory registration for the job.</param>
        /// <param name="configure">
        /// The action to configure custom options.
        /// This will override the what is in <see cref="IConfiguration"/> providers.
        /// </param>
        /// <param name="sectionName">The section name for the job configurations. The default value is SchedulerJobs.</param>
        /// <param name="jobName">The name of the job.</param>
        /// <returns></returns>
        /// <remarks>
        /// By default each run calls the factory in its own dependency injection scope
        /// (<see cref="SchedulerOptions.UseScopePerRun"/>). The scheduler disposes the instance the factory returns
        /// after each run, or once when the host's service provider is disposed if scoping is off.
        /// A factory that returns a shared disposable instance needs <c>UseScopePerRun = false</c>.
        /// Neither <typeparamref name="TJob"/> nor <see cref="IScheduledJob"/> is registered as a service.
        /// </remarks>
        public IServiceCollection AddJob<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TJob>(
            Func<IServiceProvider, TJob> factory,
            Action<SchedulerOptions>? configure = default,
            string sectionName = "SchedulerJobs",
            string? jobName = default) where TJob : class, IScheduledJob
        {
            AddJobDescriptor(jobName ?? typeof(TJob).Name, factory);

            AddJobOptions<TJob>(sectionName, jobName, configure);

            return Services;
        }

        /// <summary>
        /// Add Custom Scheduler <see cref="IScheduledJob"/> Job with factory registration and Custom TJobOptions options type.
        /// </summary>
        /// <typeparam name="TJob">The type of the job.</typeparam>
        /// <typeparam name="TJobOptions">The type of the options.</typeparam>
        /// <param name="factory">The factory to register the job with.</param>
        /// <param name="configure">
        /// The action to configure custom options.
        /// Applied before configuration is bound; values in <see cref="IConfiguration"/> win.
        /// </param>
        /// <param name="sectionName">The section name for the configurations.</param>
        /// <param name="jobName">The name of the job.</param>
        /// <returns></returns>
        /// <remarks>
        /// By default each run calls the factory in its own dependency injection scope
        /// (<see cref="SchedulerOptions.UseScopePerRun"/>). The scheduler disposes the instance the factory returns
        /// after each run, or once when the host's service provider is disposed if scoping is off.
        /// A factory that returns a shared disposable instance needs <c>UseScopePerRun = false</c>.
        /// Neither <typeparamref name="TJob"/> nor <see cref="IScheduledJob"/> is registered as a service.
        /// </remarks>
#if NET
        [RequiresUnreferencedCode(ReflectionBindingMessage)]
        [RequiresDynamicCode(ReflectionBindingMessage)]
#endif
        public IServiceCollection AddJob<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TJob, TJobOptions>(
            Func<IServiceProvider, TJob> factory,
            Action<TJobOptions>? configure = default,
            string sectionName = "SchedulerJobs",
            string? jobName = default)
            where TJob : class, IScheduledJob
            where TJobOptions : SchedulerOptions, new()
        {
            var name = jobName ?? typeof(TJob).Name;

            AddJobDescriptor(name, factory);

            AddReflectionBoundJobOptions(configure, sectionName, name);

            return Services;
        }

        /// <summary>
        /// Add Custom Scheduler <see cref="IScheduledJob"/> Job instance with custom <see cref="SchedulerOptions"/> options.
        /// </summary>
        /// <typeparam name="TJob">The type of the job.</typeparam>
        /// <typeparam name="TJobOptions">The options for the job.</typeparam>
        /// <param name="configure">
        /// The action to configure custom options.
        /// Applied before configuration is bound; values in <see cref="IConfiguration"/> win.
        /// </param>
        /// <param name="sectionName"></param>
        /// <param name="jobName">The name of the job, use this for options as well.</param>
        /// <returns></returns>
        /// <remarks>
        /// By default each run resolves a new <typeparamref name="TJob"/> in its own dependency injection scope
        /// (<see cref="SchedulerOptions.UseScopePerRun"/>). The job is not registered as an <see cref="IScheduledJob"/> service.
        /// </remarks>
#if NET
        [RequiresUnreferencedCode(ReflectionBindingMessage)]
        [RequiresDynamicCode(ReflectionBindingMessage)]
#endif
        public IServiceCollection AddJob<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TJob, TJobOptions>(
                Action<TJobOptions>? configure = default,
                string sectionName = "SchedulerJobs",
                string? jobName = null)
                where TJob : class, IScheduledJob
                where TJobOptions : SchedulerOptions, new()
        {
            var name = jobName ?? typeof(TJob).Name;

            AddJobDescriptor<TJob>(name);

            AddReflectionBoundJobOptions(configure, sectionName, name);

            return Services;
        }

        /// <summary>
        /// Adds a job with custom <typeparamref name="TJobOptions"/> options that the application binds itself.
        /// Safe for trimming and Native AOT.
        /// </summary>
        /// <typeparam name="TJob">The type of the job.</typeparam>
        /// <typeparam name="TJobOptions">The type of the options.</typeparam>
        /// <param name="bind">
        /// Binds the options from the job's configuration section (<c>{sectionName}:{jobName}</c>).
        /// It must copy every value the job needs, including the <see cref="SchedulerOptions"/> members,
        /// for example with <c>section.Bind(options)</c> and the configuration binding source generator.
        /// </param>
        /// <param name="configure">
        /// The action to configure custom options.
        /// This will override the what is in <see cref="IConfiguration"/> providers.
        /// </param>
        /// <param name="sectionName">The section name for the job configurations. The default value is SchedulerJobs.</param>
        /// <param name="jobName">The name of the job.</param>
        /// <returns></returns>
        /// <remarks>
        /// Job instances are resolved as for <c>AddJob</c>.
        /// </remarks>
        public IServiceCollection AddJobWithBinding<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TJob, TJobOptions>(
            Action<TJobOptions, IConfiguration> bind,
            Action<TJobOptions>? configure = default,
            string sectionName = "SchedulerJobs",
            string? jobName = null)
            where TJob : class, IScheduledJob
            where TJobOptions : SchedulerOptions, new()
        {
            if (bind is null)
            {
                throw new ArgumentNullException(nameof(bind));
            }

            var name = jobName ?? typeof(TJob).Name;

            AddJobDescriptor<TJob>(name);

            AddApplicationBoundJobOptions(bind, configure, sectionName, name);

            return Services;
        }

        /// <summary>
        /// Adds a job with custom <typeparamref name="TJobOptions"/> options that the application binds itself, using a factory registration.
        /// Safe for trimming and Native AOT.
        /// </summary>
        /// <typeparam name="TJob">The type of the job.</typeparam>
        /// <typeparam name="TJobOptions">The type of the options.</typeparam>
        /// <param name="factory">The factory to register the job with.</param>
        /// <param name="bind">
        /// Binds the options from the job's configuration section (<c>{sectionName}:{jobName}</c>).
        /// It must copy every value the job needs, including the <see cref="SchedulerOptions"/> members,
        /// for example with <c>section.Bind(options)</c> and the configuration binding source generator.
        /// </param>
        /// <param name="configure">
        /// The action to configure custom options.
        /// This will override the what is in <see cref="IConfiguration"/> providers.
        /// </param>
        /// <param name="sectionName">The section name for the job configurations. The default value is SchedulerJobs.</param>
        /// <param name="jobName">The name of the job.</param>
        /// <returns></returns>
        /// <remarks>
        /// Job instances are created and disposed as for the <c>AddJob</c> factory overloads.
        /// </remarks>
        public IServiceCollection AddJobWithBinding<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TJob, TJobOptions>(
            Func<IServiceProvider, TJob> factory,
            Action<TJobOptions, IConfiguration> bind,
            Action<TJobOptions>? configure = default,
            string sectionName = "SchedulerJobs",
            string? jobName = null)
            where TJob : class, IScheduledJob
            where TJobOptions : SchedulerOptions, new()
        {
            if (bind is null)
            {
                throw new ArgumentNullException(nameof(bind));
            }

            var name = jobName ?? typeof(TJob).Name;

            AddJobDescriptor(name, factory);

            AddApplicationBoundJobOptions(bind, configure, sectionName, name);

            return Services;
        }

        private void AddJobDescriptor<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TJob>(string name)
            where TJob : class, IScheduledJob
        {
            Services.TryAddTransient<TJob>();
            Services.AddSingleton(new JobDescriptor(name, typeof(TJob)));
        }

        private void AddJobDescriptor<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TJob>(string name, Func<IServiceProvider, TJob> factory)
            where TJob : class, IScheduledJob
        {
            if (factory is null)
            {
                throw new ArgumentNullException(nameof(factory));
            }

            // no TJob service: the factory may take non-DI arguments, or TJob may be an interface.
            Services.TryAddSingleton<FactoryJobDisposer>();
            Services.AddSingleton(new JobDescriptor(name, typeof(TJob), factory));
        }

        private void AddJobOptions<TJob>(
            string sectionName = "SchedulerJobs",
            string? jobName = default,
            Action<SchedulerOptions>? configure = null)
             where TJob : class, IScheduledJob
        {
            var name = jobName ?? typeof(TJob).Name;

            Services.AddSchedulerOptionsBinding(
                $"{sectionName}:{name}",
                name,
                o =>
                {
                    configure?.Invoke(o);
                    o.JobName = name;
                });

            AddStoreChangeTokenSource(name);
        }

        private void AddStoreChangeTokenSource(string name)
        {
            Services.AddSingleton<IOptionsChangeTokenSource<SchedulerOptions>>(
                sp => new StoreChangeTokenSource(
                    name,
                    sp.GetService<ISchedulerOptionsStore>(),
                    sp.GetService<ILogger<SchedulerRegistration>>()));
        }

#if NET
        [RequiresUnreferencedCode(ReflectionBindingMessage)]
        [RequiresDynamicCode(ReflectionBindingMessage)]
#endif
        private void AddReflectionBoundJobOptions<TJobOptions>(
            Action<TJobOptions>? configure,
            string sectionName,
            string name) where TJobOptions : SchedulerOptions, new()
        {
            AddJobOptions<TJobOptions>(
                (options, section) =>
                {
                    configure?.Invoke(options);
                    options.JobName = name;
                    // reflection binding is intended (callers carry RequiresUnreferencedCode). A delegate keeps the
                    // binding generator off this generic call, which it cannot intercept (SYSLIB1104).
                    Action<object> reflectionBind = section.Bind;
                    reflectionBind(options);
                },
                sectionName,
                name);
        }

        private void AddApplicationBoundJobOptions<TJobOptions>(
            Action<TJobOptions, IConfiguration> bind,
            Action<TJobOptions>? configure,
            string sectionName,
            string name) where TJobOptions : SchedulerOptions, new()
        {
            AddJobOptions<TJobOptions>(
                (options, section) =>
                {
                    bind(options, section);
                    configure?.Invoke(options);
                    options.JobName = name;
                },
                sectionName,
                name);
        }

        private void AddJobOptions<TJobOptions>(
            Action<TJobOptions, IConfiguration> apply,
            string sectionName,
            string name) where TJobOptions : SchedulerOptions, new()
        {
            var path = $"{sectionName}:{name}";

            // named options used within the job.
            Services.AddOptions<TJobOptions>(name)
                .Configure<IConfiguration>((options, configuration) => apply(options, configuration.GetSection(path)));

            // the scheduler's view of the job: reloaded through the section's change token.
            Services.AddConfigurationChangeTokenSource<SchedulerOptions>(path, name);
            AddStoreChangeTokenSource(name);

            // the named options above are already that view; copying them onto themselves would recurse.
            if (typeof(TJobOptions) == typeof(SchedulerOptions))
            {
                return;
            }

            Services.AddOptions<SchedulerOptions>(name)
                .Configure<IServiceProvider>((o, sp) =>
                {
                    // a fresh bind: the cached IOptionsMonitor<TJobOptions> does not see a configuration reload.
                    var options = sp.GetRequiredService<IOptionsFactory<TJobOptions>>().Create(name);

                    o.CronSchedule = options.CronSchedule;
                    o.CronTimeZone = options.CronTimeZone;
                    o.CronJitterSeed = options.CronJitterSeed;
                    o.RunImmediately = options.RunImmediately;
                    o.OverlapPolicy = options.OverlapPolicy;
                    o.UseScopePerRun = options.UseScopePerRun;
                    o.JobName = options.JobName;
                });
        }
    }
}
