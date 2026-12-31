using CronSchedulerDashboardSample.Auth;
using CronSchedulerDashboardSample.Jobs;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

const string AdminPolicy = "CronAdmin";

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddStartupJob<WarmupStartupJob>();

if (builder.Configuration.GetValue<bool>("Demo:FailStartupJob"))
{
    builder.Services.AddStartupJob<FailingStartupJob>();
}

// counts FlakyJob runs across the job instances that each run creates.
builder.Services.AddSingleton<FlakyJobState>();

// empty by default: schedule edits and pause state are then kept in memory only.
var sqliteStore = builder.Configuration["Storage:Sqlite"];

// every job reads its schedule from SchedulerJobs:{job name} in appsettings.json.
builder.Services.AddScheduler(scheduler =>
{
    scheduler.AddJob<HeartbeatJob, DemoJobOptions>();
    scheduler.AddJob<ReportJob, DemoJobOptions>();
    scheduler.AddJob<FlakyJob, DemoJobOptions>();
    scheduler.AddJob<CleanupJob, DemoJobOptions>();

    if (!string.IsNullOrWhiteSpace(sqliteStore))
    {
        scheduler.UseSqliteStore(sqliteStore);
    }
});

builder.Services
    .AddAuthentication(DemoAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, DemoAuthenticationHandler>(DemoAuthenticationHandler.SchemeName, configureOptions: null);

builder.Services
    .AddAuthorizationBuilder()
    .AddPolicy(AdminPolicy, policy => policy.RequireRole(DemoAuthenticationHandler.AdminRole));

builder.Services.AddCronSchedulerDashboard();
builder.Services.AddCronSchedulerMcp(options => options.AllowScheduleEdits = true);
builder.Services.AddHealthChecks().AddCronScheduler();

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();

// both endpoints refuse every request unless a policy is attached.
app.MapCronSchedulerDashboard("/cron").RequireAuthorization(AdminPolicy);
app.MapCronSchedulerMcp("/mcp").RequireAuthorization(AdminPolicy);
app.MapHealthChecks("/healthz");
app.MapGet("/", () => Results.Redirect("/cron/"));

await app.RunStartupJobsAsync();

await app.RunAsync();
