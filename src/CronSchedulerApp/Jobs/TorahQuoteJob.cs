using System;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Scheduler;

using CronSchedulerApp.Services;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CronSchedulerApp.Jobs;

public class TorahQuoteJob : IScheduledJobWithContext
{
    private readonly TorahQuoteJobOptions _options;
    private readonly TorahVerses _torahVerses;
    private readonly TorahService _service;
    private readonly ILogger<TorahQuoteJob> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="TorahQuoteJob"/> class.
    /// </summary>
    /// <param name="options"></param>
    /// <param name="service"></param>
    /// <param name="torahVerses"></param>
    /// <param name="logger"></param>
    public TorahQuoteJob(
        IOptionsMonitor<TorahQuoteJobOptions> options,
        TorahService service,
        TorahVerses torahVerses,
        ILogger<TorahQuoteJob> logger)
    {
        _options = options.Get(Name);
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _torahVerses = torahVerses ?? throw new ArgumentNullException(nameof(torahVerses));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    // job name and options name must match.
    public string Name { get; } = nameof(TorahQuoteJob);

    // the scheduler calls this overload for jobs that implement IScheduledJobWithContext.
    public Task ExecuteAsync(JobExecutionContext context, CancellationToken cancellationToken)
    {
        _logger.LogInformation("{jobName} run {runId} started by {trigger}", context.JobName, context.RunId, context.Trigger);

        return ExecuteAsync(cancellationToken);
    }

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        var index = new Random().Next(_options.Verses.Length);
        var exp = _options.Verses[index];

        _torahVerses.Current = await _service.GetVersesAsync(exp, cancellationToken);
    }
}
