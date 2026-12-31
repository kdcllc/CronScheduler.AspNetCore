using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using Xunit;

namespace CronScheduler.UnitTest.Mcp;

public class McpAuthorizationTests
{
    private const string Message =
        "CronScheduler MCP endpoint requires authorization. Chain .RequireAuthorization(...) on MapCronSchedulerMcp.";

    private const string Trigger =
        """{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"trigger_job","arguments":{"name":"report job"}}}""";

    [Fact]
    public async Task No_policy_refuses_every_mapped_method()
    {
        await using var host = await McpTestHost.StartAsync(new() { RequireAuthorization = false });

        var methods = host.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .SelectMany(e => e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? new[] { "GET" })
            .Append("POST")
            .Distinct()
            .ToArray();

        foreach (var method in methods)
        {
            using var response = await SendAsync(host, new HttpMethod(method));

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal(Message, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }

        Assert.Empty(host.Monitor.GetRuns(McpTestHost.JobName));
    }

    [Fact]
    public async Task AllowAnonymous_is_refused_even_with_a_policy()
    {
        await using var host = await McpTestHost.StartAsync(new() { Conventions = c => c.AllowAnonymous() });

        using var response = await SendAsync(host, HttpMethod.Post);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(host.Monitor.GetRuns(McpTestHost.JobName));
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, true, false)]
    public async Task A_policy_rejects_an_anonymous_request(bool requireAuthorization, bool fallback, bool useAuthorization)
    {
        await using var host = await McpTestHost.StartAsync(new()
        {
            RequireAuthorization = requireAuthorization,
            FallbackPolicy = fallback,
            UseAuthorization = useAuthorization
        });

        using var response = await SendAsync(host, HttpMethod.Post, authenticated: false);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(host.Monitor.GetRuns(McpTestHost.JobName));
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, true, false)]
    public async Task An_authenticated_client_uses_the_tools(bool requireAuthorization, bool fallback, bool useAuthorization)
    {
        await using var host = await McpTestHost.StartAsync(new()
        {
            RequireAuthorization = requireAuthorization,
            FallbackPolicy = fallback,
            UseAuthorization = useAuthorization
        });
        await using var client = await host.ConnectAsync();

        var jobs = await McpTestHost.CallJsonAsync(client, "list_jobs");

        Assert.Equal(1, jobs.GetArrayLength());
    }

    [Fact]
    public async Task RequireAuthorization_without_UseAuthorization_is_not_served()
    {
        await using var host = await McpTestHost.StartAsync(new() { UseAuthorization = false });

        using var response = await SendAsync(host, HttpMethod.Post);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Empty(host.Monitor.GetRuns(McpTestHost.JobName));
    }

    [Fact]
    public async Task Mapping_without_the_scheduler_names_the_missing_call()
    {
        using var host = new HostBuilder()
            .ConfigureWebHost(web => web
                .UseKestrel()
                .UseUrls("http://127.0.0.1:0")
                .ConfigureServices(services =>
                {
                    services.AddRouting();
                    services.AddCronSchedulerMcp();
                })
                .Configure(app =>
                {
                    app.UseRouting();
                    app.UseEndpoints(endpoints =>
                    {
                        var error = Assert.Throws<InvalidOperationException>(() => endpoints.MapCronSchedulerMcp());
                        Assert.Contains("AddScheduler()", error.Message);
                    });
                }))
            .Build();

        await host.StartAsync(TestContext.Current.CancellationToken);
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<HttpResponseMessage> SendAsync(McpTestHost host, HttpMethod method, bool authenticated = true)
    {
        using var request = new HttpRequestMessage(method, "/mcp/cronscheduler");
        request.Headers.Add("Accept", "application/json, text/event-stream");

        if (authenticated)
        {
            request.Headers.Add("X-Test-User", "1");
        }

        if (method != HttpMethod.Get)
        {
            request.Content = new StringContent(Trigger, Encoding.UTF8, "application/json");
        }

        return await host.Http.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
