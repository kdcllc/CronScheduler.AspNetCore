# CronSchedulerWorker

[![Publish](https://github.com/kdcllc/CronScheduler.AspNetCore/actions/workflows/publish.yml/badge.svg?branch=master)](https://github.com/kdcllc/CronScheduler.AspNetCore/actions/workflows/publish.yml)
[![PR CI](https://github.com/kdcllc/CronScheduler.AspNetCore/actions/workflows/pr.yml/badge.svg)](https://github.com/kdcllc/CronScheduler.AspNetCore/actions/workflows/pr.yml)
[![CodeQL](https://github.com/kdcllc/CronScheduler.AspNetCore/actions/workflows/codeql.yml/badge.svg)](https://github.com/kdcllc/CronScheduler.AspNetCore/actions/workflows/codeql.yml)
[![CronScheduler.Extensions](https://img.shields.io/nuget/v/CronScheduler.Extensions.svg?label=CronScheduler.Extensions)](https://www.nuget.org/packages/CronScheduler.Extensions)
[![CronScheduler.Extensions preview](https://img.shields.io/nuget/vpre/CronScheduler.Extensions.svg?label=preview)](https://www.nuget.org/packages/CronScheduler.Extensions/absoluteLatest)
[![Downloads](https://img.shields.io/nuget/dt/CronScheduler.Extensions.svg)](https://www.nuget.org/packages/CronScheduler.Extensions)

*Preview (prerelease) packages are published to nuget.org. Install the latest preview with `dotnet add package CronScheduler.Extensions --prerelease`.*

This .NET Core Worker application demonstrates various scheduled jobs and how to use them. It includes examples of background tasks, startup jobs, and scheduled jobs using the CronScheduler library.

![I Stand With Israel](../../img/IStandWithIsrael.png)

[![buymeacoffee](https://www.buymeacoffee.com/assets/img/custom_images/orange_img.png)](https://www.buymeacoffee.com/vyve0og)

## Give a Star! :star:

If you like or are using this project to learn or start your solution, please give it a star. Thanks!

## Using Scheduled Jobs in .NET Core Worker Application

This application demonstrates how to use scheduled jobs in a .NET Core Worker application. The application leverages the CronScheduler library to manage and execute scheduled tasks. Below are the steps to add and configure scheduled jobs:

### Version 5.0 Features

- Every run has its own dependency injection scope (`UseScopePerRun`, default `true`), so jobs can inject scoped services.
- `TestJob` implements `IScheduledJobWithContext` and logs the `RunId` and `Trigger` of each run.
- `OverlapPolicy` (`Skip` by default, `QueueOne`, `Allow`) controls a run that is due while the previous one is active.

### Job Details

#### TestJob

This job is a simple test job that logs its execution.

### Adding a Scheduled Job

1. **Create a Job Class**: Implement the `IScheduledJob` interface in your job class. For example:

    ```csharp
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using CronScheduler.Extensions.Scheduler;
    using Microsoft.Extensions.Logging;

    public class MyScheduledJob : IScheduledJob
    {
        private readonly ILogger<MyScheduledJob> _logger;

        public MyScheduledJob(ILogger<MyScheduledJob> logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public string Name { get; } = nameof(MyScheduledJob);

        public async Task ExecuteAsync(CancellationToken cancellationToken)
        {
            _logger.LogInformation("Executing scheduled job: {jobName}", Name);
            // Your job logic here
            await Task.CompletedTask;
        }
    }
    ```

2. **Configure Job Options**: Create a class that inherits from `SchedulerOptions` to define job-specific options.

    ```csharp
    using CronScheduler.Extensions.Scheduler;

    public class MyScheduledJobOptions : SchedulerOptions
    {
        public string SomeOption { get; set; } = string.Empty;
    }
    ```

3. **Register the Job**: In your `Program.cs`, register the job and its options with the scheduler. Additionally, add a custom error processing for internal errors using an unobserved task exception handler.

    ```csharp
    services.AddScheduler(builder =>
    {
        builder.AddJob<MyScheduledJob, MyScheduledJobOptions>();

        // Add a custom error processing for internal errors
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
    ```

### Adding Jobs on the Fly

Jobs can also be added on the fly and configured from a database class where the options are stored using the following syntax:

```csharp
var jobOptions = await _dbContext.JobOptions.FindAsync("TestJob");
_schedulerRegistration.AddOrUpdate(new TestJob(jobOptions, _loggerFactory.CreateLogger<TestJob>()), jobOptions);
```

### Sample Job Options

Below are sample options for configuring the jobs in the `appsettings.json` file:

```json
{
  "SchedulerJobs": {
    "TestJob": {
      "RunImmediately": true,
      "CronSchedule": "H/10 * * * * *",
      "CronJitterSeed": 1207,
      "OverlapPolicy": "Skip",
      "UseScopePerRun": true
    }
  }
}
```

Cronos 0.13.0 uses `CronJitterSeed` with the `H` character to choose deterministic offsets. The example distributes the worker's ten-second schedule while keeping the result stable across restarts. Existing five-field, six-field, macro, time-zone, and special-character expressions remain compatible.

Registered schedules also support reverse lookup through `schedulerRegistration.Jobs[jobName].GetPreviousOccurrence(DateTimeOffset.UtcNow)`.

### Running the Application

#### Docker Container

1. **Build the Docker Image**: Use the following command to build the Docker image.

    ```bash
    docker build --pull --rm -f "src/CronSchedulerWorker/Dockerfile" -t cronschedulerworker:latest .
    ```

2. **Run the Docker Container**: Use the following command to run the Docker container.

    ```bash
    docker run --rm -d cronschedulerworker:latest
    ```

#### Run `dotnet`

1. **Build and Run**: Build and run your application using the following commands. The scheduled jobs will be executed based on their configured schedules.

    ```bash
    # Navigate to the project directory
    cd src/CronSchedulerWorker

    # Build the project
    dotnet build

    # Run the project
    dotnet run
    ```

## Windows Service

[.NET Core Workers as Windows Services](https://devblogs.microsoft.com/aspnet/net-core-workers-as-windows-services/)

## Systemd

[.NET Core and systemd Linux](https://devblogs.microsoft.com/dotnet/net-core-and-systemd/)
