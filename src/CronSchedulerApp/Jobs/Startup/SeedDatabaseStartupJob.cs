using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.StartupInitializer;

using CronSchedulerApp.Data;

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CronSchedulerApp.Jobs.Startup
{
    /// <summary>
    /// This jobs demonstrates how to use EF context to seed the database before any request being served.
    /// It ensures that DB exists, creates 5 users and the Admin role, and in Development a demo admin.
    /// </summary>
    public class SeedDatabaseStartupJob : IStartupJob
    {
        public const string AdminRole = "Admin";

        private const string DemoAdminEmail = "admin@example.com";

        // not a secret: the demo admin is created in Development only.
        private const string DemoAdminPassword = "Demo-Admin-123!";

        private readonly ApplicationDbContext _dbContext;
        private readonly ILogger<SeedDatabaseStartupJob> _logger;
        private readonly UserManager<IdentityUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly IHostEnvironment _environment;

        public SeedDatabaseStartupJob(
            ApplicationDbContext dbContext,
            UserManager<IdentityUser> userManager,
            RoleManager<IdentityRole> roleManager,
            IHostEnvironment environment,
            ILogger<SeedDatabaseStartupJob> logger)
        {
            _dbContext = dbContext ?? throw new System.ArgumentNullException(nameof(dbContext));
            _logger = logger ?? throw new System.ArgumentNullException(nameof(logger));
            _userManager = userManager ?? throw new System.ArgumentNullException(nameof(userManager));
            _roleManager = roleManager ?? throw new System.ArgumentNullException(nameof(roleManager));
            _environment = environment ?? throw new System.ArgumentNullException(nameof(environment));
        }

        public async Task ExecuteAsync(CancellationToken cancellationToken = default)
        {
            _logger.LogInformation("{job} started.", nameof(SeedDatabaseStartupJob));

            // await for docker container to come up.
            // await Task.Delay(TimeSpan.FromSeconds(40));
            await _dbContext.Database.EnsureCreatedAsync(cancellationToken);

            for (var i = 0; i < 5; i++)
            {
                var user = $"demo{i}@kingdavidconsulting.com";

                var defaultUser = new IdentityUser
                {
                    UserName = user,
                    Email = user,
                    EmailConfirmed = true
                };

                await _userManager.CreateAsync(defaultUser, $"P@ss@word{i}");
            }

            if (!await _roleManager.RoleExistsAsync(AdminRole))
            {
                await _roleManager.CreateAsync(new IdentityRole(AdminRole));
            }

            if (_environment.IsDevelopment())
            {
                await SeedDemoAdminAsync();
            }

            _logger.LogInformation("{job} ended.", nameof(SeedDatabaseStartupJob));
        }

        private async Task SeedDemoAdminAsync()
        {
            var admin = await _userManager.FindByEmailAsync(DemoAdminEmail);
            if (admin == null)
            {
                admin = new IdentityUser
                {
                    UserName = DemoAdminEmail,
                    Email = DemoAdminEmail,
                    EmailConfirmed = true
                };

                await _userManager.CreateAsync(admin, DemoAdminPassword);
            }

            // an account someone else registered under this email has another password and gets no role.
            if (await _userManager.CheckPasswordAsync(admin, DemoAdminPassword)
                && !await _userManager.IsInRoleAsync(admin, AdminRole))
            {
                await _userManager.AddToRoleAsync(admin, AdminRole);
            }
        }
    }
}
