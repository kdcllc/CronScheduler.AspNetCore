namespace CronScheduler.Extensions.Monitoring;

/// <summary>
/// Options of the scheduler monitor.
/// </summary>
public sealed class SchedulerMonitorOptions
{
    /// <summary>
    /// Gets or sets the number of run records kept per job. The valid range is 1 to 1000. Default value is 50.
    /// </summary>
    public int HistorySize { get; set; } = 50;

    /// <summary>
    /// Gets or sets a value indicating whether exception details are captured. Default value is true.
    /// When false, <see cref="JobRunRecord.ErrorDetail"/> stays <see langword="null"/>.
    /// </summary>
    public bool CaptureExceptionDetails { get; set; } = true;

    /// <summary>
    /// Gets or sets the maximum length of <see cref="JobRunRecord.ErrorDetail"/>. The valid range is 256 to 65536.
    /// Default value is 8192.
    /// </summary>
    public int MaxErrorDetailLength { get; set; } = 8192;
}
