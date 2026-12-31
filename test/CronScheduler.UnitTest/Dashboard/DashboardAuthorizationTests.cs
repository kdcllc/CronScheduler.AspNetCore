using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading.Tasks;

using CronScheduler.Dashboard;
using CronScheduler.UnitTest.TestJobs;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Xunit;

namespace CronScheduler.UnitTest.Dashboard;

public class DashboardAuthorizationTests
{
    private const string Message =
        "CronScheduler dashboard requires authorization. Chain .RequireAuthorization(...) on MapCronSchedulerDashboard.";

    public static TheoryData<string> Urls => new()
    {
        "/cron",
        "/cron/",
        "/cron/assets/app.js",
        "/cron/assets/nope.js",
        "/cron/api/config",
        "/cron/api/jobs",
        "/cron/api/job?name=report%20job",
        "/cron/api/job/runs?name=report%20job",
        "/cron/api/job/occurrences?name=report%20job"
    };

    [Theory]
    [MemberData(nameof(Urls))]
    public async Task No_policy_is_403(string url)
    {
        await using var host = await DashboardTestHost.StartAsync(new() { RequireAuthorization = false });

        await AssertDeniedAsync(await host.GetAsync(url));
    }

    [Theory]
    [MemberData(nameof(Urls))]
    public async Task AllowAnonymous_is_403_even_with_a_policy(string url)
    {
        await using var host = await DashboardTestHost.StartAsync(new() { Conventions = c => c.AllowAnonymous() });

        await AssertDeniedAsync(await host.GetAsync(url));
    }

    [Fact]
    public async Task No_policy_refuses_mutations()
    {
        await using var host = await DashboardTestHost.StartAsync(new() { RequireAuthorization = false });

        await AssertDeniedAsync(await host.SendAsync(HttpMethod.Post, "/cron/api/jobs/report%20job/trigger"));
        await AssertDeniedAsync(await host.SendAsync(HttpMethod.Post, "/cron/api/job/trigger?name=report%20job"));
        await AssertDeniedAsync(await host.SendAsync(HttpMethod.Post, "/cron/api/job/pause?name=report%20job"));
        await AssertDeniedAsync(await host.SendAsync(HttpMethod.Post, "/cron/api/job/resume?name=report%20job"));
        await AssertDeniedAsync(await host.SendAsync(
            HttpMethod.Put, "/cron/api/job/schedule?name=report%20job", "{\"cronSchedule\":\"* * * * *\"}"));

        Assert.Empty(host.Monitor.GetRuns(DashboardTestHost.JobName));
    }

    [Theory]
    [MemberData(nameof(Urls))]
    public async Task RequireAuthorization_rejects_an_anonymous_request(string url)
    {
        await using var host = await DashboardTestHost.StartAsync();

        using var response = await host.GetAsync(url, authenticated: false);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("/cron/", HttpStatusCode.OK)]
    [InlineData("/cron/assets/app.js", HttpStatusCode.OK)]
    [InlineData("/cron/api/jobs", HttpStatusCode.OK)]
    public async Task RequireAuthorization_serves_an_authenticated_request(string url, HttpStatusCode expected)
    {
        await using var host = await DashboardTestHost.StartAsync();

        using var response = await host.GetAsync(url);

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData(true, false, HttpStatusCode.Unauthorized)]
    [InlineData(true, true, HttpStatusCode.OK)]
    [InlineData(false, false, HttpStatusCode.Unauthorized)]
    public async Task Fallback_policy_applies(bool useAuthorization, bool authenticated, HttpStatusCode expected)
    {
        await using var host = await DashboardTestHost.StartAsync(
            new() { RequireAuthorization = false, FallbackPolicy = true, UseAuthorization = useAuthorization });

        using var response = await host.GetAsync("/cron/api/jobs", authenticated);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task RequireAuthorization_without_UseAuthorization_is_not_served()
    {
        await using var host = await DashboardTestHost.StartAsync(new() { UseAuthorization = false });

        using var response = await host.GetAsync("/cron/api/jobs");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.DoesNotContain(DashboardTestHost.JobName, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(false, HttpStatusCode.Unauthorized)]
    [InlineData(true, HttpStatusCode.OK)]
    public async Task Policy_metadata_is_enforced_without_UseAuthorization(bool authenticated, HttpStatusCode expected)
    {
        var policy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
        await using var host = await DashboardTestHost.StartAsync(new()
        {
            RequireAuthorization = false,
            UseAuthorization = false,
            Conventions = c => c.Add(b => b.Metadata.Add(policy))
        });

        using var response = await host.GetAsync("/cron/api/jobs", authenticated);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task A_policy_the_user_does_not_meet_is_403()
    {
        await using var host = await DashboardTestHost.StartAsync(new()
        {
            RequireAuthorization = false,
            UseAuthorization = false,
            Conventions = c => c.Add(b => b.Metadata.Add(new AuthorizationPolicyBuilder().RequireRole("admin").Build()))
        });

        using var response = await host.GetAsync("/cron/api/jobs");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.DoesNotContain(DashboardTestHost.JobName, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Requirement_metadata_is_added_to_the_policy()
    {
        await using var host = await DashboardTestHost.StartAsync(new()
        {
            RequireAuthorization = false,
            UseAuthorization = false,
            FallbackPolicy = true,
            Conventions = c => c.Add(b => b.Metadata.Add(new AdminOnly()))
        });

        using var response = await host.GetAsync("/cron/api/jobs");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private static async Task AssertDeniedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal(Message, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        response.Dispose();
    }

    private sealed class AdminOnly : IAuthorizationRequirementData
    {
        public IEnumerable<IAuthorizationRequirement> GetRequirements()
        {
            return new[] { new RolesAuthorizationRequirement(new[] { "admin" }) };
        }
    }
}

/// <summary>Runs alone: the test resets the process-wide warning flag of the guard.</summary>
[CollectionDefinition(nameof(DashboardWarningCollection), DisableParallelization = true)]
public class DashboardWarningCollection
{
}

[Collection(nameof(DashboardWarningCollection))]
public class DashboardAuthorizationWarningTests
{
    [Fact]
    public async Task The_missing_policy_warning_is_logged_once_across_requests()
    {
        var warned = typeof(CronSchedulerDashboardOptions).Assembly
            .GetType("CronScheduler.Internal.EndpointAuthorizationGuard", throwOnError: true)!
            .GetField("_warned", BindingFlags.NonPublic | BindingFlags.Static)!;
        warned.SetValue(null, 0);
        var logs = new LogSink();
        await using var host = await DashboardTestHost.StartAsync(new()
        {
            RequireAuthorization = false,
            Services = s => s.AddSingleton<ILoggerProvider>(logs)
        });

        using var first = await host.GetAsync("/cron/api/jobs");
        using var second = await host.GetAsync("/cron/api/jobs");

        Assert.Equal(HttpStatusCode.Forbidden, first.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, second.StatusCode);
        var warning = Assert.Single(logs.Entries, e => e.Message.StartsWith("CronScheduler dashboard requires authorization.", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Warning, warning.Level);
    }
}
