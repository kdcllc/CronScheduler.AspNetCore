using System;
using System.Collections.Generic;
using System.Threading;

using Microsoft.Extensions.Options;

namespace CronScheduler.Storage.EntityFrameworkCore.Stores;

internal sealed class CronSchedulerStoreOptionsValidator : IValidateOptions<CronSchedulerStoreOptions>
{
    public ValidateOptionsResult Validate(string? name, CronSchedulerStoreOptions options)
    {
        var failures = new List<string>();

        if (options.PollInterval != Timeout.InfiniteTimeSpan && options.PollInterval < TimeSpan.FromSeconds(1))
        {
            failures.Add($"{nameof(options.PollInterval)} must be at least 1 second or Timeout.InfiniteTimeSpan.");
        }

        if (string.IsNullOrWhiteSpace(options.TableName))
        {
            failures.Add($"{nameof(options.TableName)} must not be empty.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
