using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using CronScheduler.Extensions.Scheduler;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

using Moq;

using Xunit;

using static CronScheduler.UnitTest.Mcp.McpTestHost;

namespace CronScheduler.UnitTest.Mcp;

public class McpGuardTests
{
    public static TheoryData<string> Tools => new()
    {
        "list_jobs", "get_job", "get_job_runs", "get_next_occurrences", "list_startup_jobs", "validate_schedule",
        "trigger_job", "pause_job", "resume_job", "update_job_schedule"
    };

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task An_unguarded_endpoint_refuses_every_tool(string tool)
    {
        await using var host = await StartAsync(new()
        {
            CustomServer = true,
            RequireAuthorization = false,
            Options = o => o.AllowScheduleEdits = true
        });
        await using var client = await host.ConnectAsync(authenticated: false);
        var schedule = host.Monitor.GetJob(JobName)!.CronSchedule;

        var result = await CallAsync(client, tool, ("name", JobName), ("cronSchedule", "*/5 * * * *"));

        AssertRefused(tool, result);
        Assert.Empty(await host.DrainRunsAsync());
        Assert.False(host.Monitor.GetJob(JobName)!.IsPaused);
        Assert.Equal(schedule, host.Monitor.GetJob(JobName)!.CronSchedule);
    }

    [Theory]
    [InlineData(false, false, true, true)]
    [InlineData(false, true, false, false)]
    public async Task A_custom_endpoint_without_a_satisfied_policy_refuses(
        bool requireAuthorization,
        bool fallback,
        bool useAuthorization,
        bool authenticated)
    {
        await using var host = await StartAsync(new()
        {
            CustomServer = true,
            RequireAuthorization = requireAuthorization,
            FallbackPolicy = fallback,
            UseAuthorization = useAuthorization
        });
        await using var client = await host.ConnectAsync(authenticated);

        AssertRefused("trigger_job", await CallAsync(client, "trigger_job", ("name", JobName)));
        Assert.Empty(await host.DrainRunsAsync());
    }

    [Fact]
    public async Task AllowAnonymous_on_a_custom_endpoint_refuses_the_tools()
    {
        await using var host = await StartAsync(new()
        {
            CustomServer = true,
            Conventions = c => c.Add(b => b.Metadata.Add(new Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute()))
        });
        await using var client = await host.ConnectAsync();

        AssertRefused("trigger_job", await CallAsync(client, "trigger_job", ("name", JobName)));
        Assert.Empty(await host.DrainRunsAsync());
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task An_authenticated_caller_triggers_on_a_custom_endpoint(bool requireAuthorization, bool fallback)
    {
        await using var host = await StartAsync(new()
        {
            CustomServer = true,
            RequireAuthorization = requireAuthorization,
            FallbackPolicy = fallback
        });
        await using var client = await host.ConnectAsync();

        var result = await CallJsonAsync(client, "trigger_job", ("name", JobName));

        Assert.True(result.GetProperty("accepted").GetBoolean());
    }

    [Fact]
    public async Task Opting_out_serves_an_anonymous_caller()
    {
        await using var host = await StartAsync(new()
        {
            CustomServer = true,
            RequireAuthorization = false,
            Options = o => o.AuthorizeToolCalls = false
        });
        await using var client = await host.ConnectAsync(authenticated: false);

        var result = await CallJsonAsync(client, "trigger_job", ("name", JobName));

        Assert.True(result.GetProperty("accepted").GetBoolean());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_call_without_an_http_request_follows_the_opt_out(bool authorize)
    {
        await using var host = await StartAsync(new() { Options = o => o.AuthorizeToolCalls = authorize });

        var result = await InvokeTriggerAsync(host, TestContext.Current.CancellationToken);

        if (authorize)
        {
            AssertRefused("trigger_job", result);
            Assert.Empty(await host.DrainRunsAsync());
        }
        else
        {
            Assert.True(result.IsError != true, Text(result));
            Assert.Single(await host.DrainRunsAsync());
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("text/plain")]
    [InlineData("application/json; charset=nope")]
    [InlineData("application/json; charset=utf-7")]
    public async Task A_body_that_is_not_json_is_unsupported(string? contentType)
    {
        var logs = new LogSink();
        await using var host = await StartAsync(new() { Services = s => s.AddSingleton<ILoggerProvider>(logs) });
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp/cronscheduler");
        request.Headers.Add("Accept", "application/json, text/event-stream");
        request.Headers.Add("X-Test-User", "1");
        request.Content = new ByteArrayContent(Encoding.UTF8.GetBytes("""{"jsonrpc":"2.0","id":1,"method":"ping"}"""));

        if (contentType != null)
        {
            request.Content.Headers.TryAddWithoutValidation("Content-Type", contentType);
        }

        using var response = await host.Http.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.DoesNotContain(logs.Entries, e => e.Level >= LogLevel.Error);
    }

    [Fact]
    public async Task A_cancelled_trigger_is_a_tool_error_and_not_logged_as_one()
    {
        var logs = new LogSink();
        using var cancellation = new CancellationTokenSource();
        var control = new Mock<ISchedulerControl>();

        // the request is cancelled while the trigger is in progress.
        control.Setup(c => c.TriggerAsync(JobName, It.IsAny<CancellationToken>()))
            .Returns((string _, CancellationToken token) =>
            {
                cancellation.Cancel();
                return Task.FromCanceled<bool>(token);
            });
        await using var host = await StartAsync(new()
        {
            Options = o => o.AuthorizeToolCalls = false,
            Services = s => s.AddSingleton(control.Object).AddSingleton<ILoggerProvider>(logs)
        });

        var result = await InvokeTriggerAsync(host, cancellation.Token);

        Assert.True(result.IsError);
        Assert.Equal("The tool 'trigger_job' was cancelled.", Text(result));
        Assert.DoesNotContain(logs.Entries, e => e.Level >= LogLevel.Error);
    }

    [Theory]
    [InlineData("get_job_runs", "hh:mm:ss.fffffff")]
    [InlineData("get_job_runs", "errorMessage and errorDetail can contain exception text and stack traces (errorDetail only when CaptureExceptionDetails is on)")]
    [InlineData("list_startup_jobs", "hh:mm:ss.fffffff")]
    [InlineData("list_startup_jobs", "errorMessage can contain exception text and stack traces; these records have no errorDetail (get_job_runs has it only when CaptureExceptionDetails is on)")]
    [InlineData("validate_schedule", "pass the job's cronTimeZone: an omitted zone means server local here, while update_job_schedule keeps the job's zone")]
    public async Task Descriptions_tell_the_agent_what_to_expect(string tool, string text)
    {
        await using var host = await StartAsync();
        await using var client = await host.ConnectAsync();

        var tools = await client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Contains(text, tools.Single(t => t.Name == tool).Description);
    }

    private static void AssertRefused(string tool, CallToolResult result)
    {
        Assert.True(result.IsError);
        Assert.Equal(
            $"Not authorized to call {tool}. Secure the MCP endpoint with an authorization policy (RequireAuthorization) or set CronSchedulerMcpOptions.AuthorizeToolCalls = false if you authorize it yourself.",
            Text(result));
    }

    // calls the registered tool outside of any HTTP request, as the stdio transport does.
    private static async Task<CallToolResult> InvokeTriggerAsync(McpTestHost host, CancellationToken cancellationToken)
    {
        var tool = host.Services.GetRequiredService<IOptions<McpServerOptions>>().Value.ToolCollection!["trigger_job"];
        var parameters = new CallToolRequestParams
        {
            Name = "trigger_job",
            Arguments = new Dictionary<string, JsonElement> { ["name"] = JsonSerializer.SerializeToElement(JobName) }
        };
        var request = new RequestContext<CallToolRequestParams>(
            new Mock<McpServer>().Object,
            new JsonRpcRequest { Id = new RequestId(1), Method = "tools/call" },
            parameters)
        {
            Services = host.Services
        };

        return await tool.InvokeAsync(request, cancellationToken);
    }

    private sealed class LogSink : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<(LogLevel Level, string Message)> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName)
        {
            return this;
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Entries.Enqueue((logLevel, formatter(state, exception)));
        }

        public void Dispose()
        {
        }
    }
}
