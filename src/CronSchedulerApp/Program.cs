using System.Threading;

using CronScheduler.Extensions.Diagnostics;
using CronScheduler.Extensions.Scheduler;

using CronSchedulerApp.Data;
using CronSchedulerApp.Jobs;
using CronSchedulerApp.Jobs.Startup;
using CronSchedulerApp.Services;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

#pragma warning disable SA1516 // ElementsMustBeSeparatedByBlankLine
var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.Configure<CookiePolicyOptions>(options =>
{
    options.CheckConsentNeeded = context => true;
    options.MinimumSameSitePolicy = SameSiteMode.None;
});

builder.Services.AddDbContext<ApplicationDbContext>(options =>
{
    if (builder.Configuration["DatabaseProvider:Type"] == "Sqlite")
    {
        options.UseSqlite(builder.Configuration.GetConnectionString("SqliteConnection"));
    }

    if (builder.Configuration["DatabaseProvider:Type"] == "SqlServer")
    {
        options.UseSqlServer(builder.Configuration.GetConnectionString("SqlConnection"));
    }
});

builder.Services.AddDefaultIdentity<IdentityUser>()
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>();

builder.Services.AddControllersWithViews();
builder.Services.AddRazorPages();

builder.Services.AddScheduler(builder =>
{
    builder.Services.AddSingleton<TorahVerses>();
    builder.Services
        .AddHttpClient<TorahService>()
        .AddStandardResilienceHandler();

    builder.AddJob<TorahQuoteJob, TorahQuoteJobOptions>();
    builder.Services.AddScoped<UserService>();
    builder.AddJob<UserJob, UserJobOptions>();

    builder.AddUnobservedTaskExceptionHandler(sp =>
    {
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("CronJobs");
        return (sender, args) =>
        {
            logger?.LogError(args.Exception?.Message);
            args.SetObserved();
        };
    });
});

// traces and metrics of the scheduled jobs, written to the console.
builder.Services.AddOpenTelemetry()
    .WithTracing(tracing => tracing
        .AddSource(CronSchedulerDiagnostics.ActivitySourceName)
        .AddConsoleExporter())
    .WithMetrics(metrics => metrics
        .AddMeter(CronSchedulerDiagnostics.MeterName)
        .AddConsoleExporter());

// Identity allows self-registration, so the dashboard requires the Admin role; live schedule edits stay off.
builder.Services.AddAuthorizationBuilder()
    .AddPolicy("CronAdmin", policy => policy.RequireRole(SeedDatabaseStartupJob.AdminRole));
builder.Services.AddCronSchedulerDashboard(o =>
{
    o.Title = "CronSchedulerApp jobs";
    o.AllowScheduleEdits = false;
});
builder.Services.AddHealthChecks().AddCronScheduler();

builder.Services.AddBackgroundQueuedService(applicationOnStopWaitForTasksToComplete: true);
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

builder.Services.AddStartupJob<SeedDatabaseStartupJob>();
builder.Services.AddStartupJob<TestStartupJob>();

builder.Logging.AddConsole();
builder.Logging.AddDebug();
builder.Logging.AddConfiguration(builder.Configuration.GetSection("Logging"));

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseCookiePolicy();
app.UseAuthentication();
app.UseRouting();
app.UseAuthorization();

app.MapControllers();
app.MapDefaultControllerRoute();
app.MapRazorPages();
app.MapCronSchedulerDashboard("/cron").RequireAuthorization("CronAdmin");
app.MapHealthChecks("/healthz");

// job control endpoints are unauthenticated, so they exist in development only.
if (app.Environment.IsDevelopment())
{
    app.MapPost("/jobs/{name}/trigger", async (string name, ISchedulerControl control, ISchedulerRegistration registrations, CancellationToken cancellationToken) =>
    {
        if (await control.TriggerAsync(name, cancellationToken))
        {
            return Results.Accepted();
        }

        // false also means that OverlapPolicy.Skip dropped the run because one is active.
        return registrations.Jobs.ContainsKey(name) ? Results.Conflict() : Results.NotFound();
    });

    app.MapPost("/jobs/{name}/pause", (string name, ISchedulerControl control) =>
        control.Pause(name) ? Results.Ok() : Results.NotFound());

    app.MapPost("/jobs/{name}/resume", (string name, ISchedulerControl control) =>
        control.Resume(name) ? Results.Ok() : Results.NotFound());
}

await app.RunStartupJobsAsync();
await app.RunAsync();
#pragma warning restore SA1516 // ElementsMustBeSeparatedByBlankLine
