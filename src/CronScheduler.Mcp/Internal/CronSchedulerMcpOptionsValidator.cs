using Microsoft.Extensions.Options;

namespace CronScheduler.Mcp.Internal;

internal sealed class CronSchedulerMcpOptionsValidator : IValidateOptions<CronSchedulerMcpOptions>
{
    public ValidateOptionsResult Validate(string? name, CronSchedulerMcpOptions options)
    {
        return options.MaxRuns >= 1 && options.MaxRuns <= 100
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail("CronSchedulerMcpOptions.MaxRuns must be from 1 to 100.");
    }
}
