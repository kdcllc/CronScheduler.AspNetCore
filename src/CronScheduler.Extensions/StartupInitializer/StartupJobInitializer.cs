using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Diagnostics;

using Microsoft.Extensions.Logging;

namespace CronScheduler.Extensions.StartupInitializer;

public class StartupJobInitializer
{
    private readonly ILogger<StartupJobInitializer> _logger;
    private readonly IEnumerable<IStartupJob> _startupJobs;

    /// <summary>
    /// Initializes a new instance of the <see cref="StartupJobInitializer"/> class.
    /// </summary>
    /// <param name="startupJobs"></param>
    /// <param name="loggerFactory"></param>
    public StartupJobInitializer(IEnumerable<IStartupJob> startupJobs, ILoggerFactory loggerFactory)
    {
        _logger = loggerFactory.CreateLogger<StartupJobInitializer>();

        _startupJobs = startupJobs;
    }

    /// <summary>
    /// Starts jobs for all of the registered <see cref="IStartupJob"/> instances.
    /// </summary>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    public async Task StartJobsAsync(CancellationToken cancellationToken)
    {
        try
        {
            var jobCount = _startupJobs.ToList().Count;

            _logger.StartupJobsStarting(nameof(StartupJobInitializer), jobCount);

            foreach (var job in _startupJobs)
            {
                cancellationToken.ThrowIfCancellationRequested();

                using var activity = CronSchedulerInstrumentation.StartStartupJobRun(job.GetType());

                try
                {
                    await job.ExecuteAsync(cancellationToken).ConfigureAwait(false);
                    _logger.StartupJobCompleted(job.GetType());
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    CronSchedulerInstrumentation.SetError(activity, ex);
                    _logger.StartupJobFailed(job.GetType(), ex.Message);
                }
            }

            _logger.StartupJobsCompleted(nameof(StartupJobInitializer), jobCount);
        }
        catch (Exception ex)
        {
            _logger.StartupInitializationFailed(nameof(StartupJobInitializer), ex.Message);
            throw;
        }
    }
}
