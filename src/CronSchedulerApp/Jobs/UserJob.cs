using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Scheduler;

using CronSchedulerApp.Services;

using Microsoft.Extensions.Options;

namespace CronSchedulerApp.Jobs;

public class UserJob : IScheduledJob
{
    private readonly UserJobOptions _options;
    private readonly UserService _userService;

    // each run has its own dependency injection scope, so a scoped service can be injected directly.
    public UserJob(
        UserService userService,
        IOptionsMonitor<UserJobOptions> options)
    {
        _options = options.Get(Name);
        _userService = userService ?? throw new ArgumentNullException(nameof(userService));
    }

    public string Name { get; } = nameof(UserJob);

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        var users = _userService.GetUsers();

        foreach (var user in users)
        {
            await _userService.AddClaimAsync(user, new Claim(_options.ClaimName, DateTime.UtcNow.ToString()));
        }
    }
}
