using System;

using CronScheduler.Extensions.Monitoring;
using CronScheduler.Internal;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;

namespace Microsoft.AspNetCore.Builder;

/// <summary>
/// Maps the CronScheduler MCP endpoint.
/// </summary>
public static class CronSchedulerMcpEndpointRouteBuilderExtensions
{
    private const string MissingPolicyMessage =
        "CronScheduler MCP endpoint requires authorization. Chain .RequireAuthorization(...) on MapCronSchedulerMcp.";

    /// <summary>
    /// Maps the MCP endpoint of the application. Every request is refused unless an authorization policy applies:
    /// chain <c>RequireAuthorization</c> on the returned builder, or configure a fallback policy.
    /// </summary>
    /// <remarks>
    /// This endpoint guard applies only to the endpoint mapped here. On an endpoint the application maps with
    /// <c>MapMcp</c>, the CronScheduler tools still authorize every call.
    /// A <c>POST</c> whose content type is not JSON is answered with <c>415</c>.
    /// </remarks>
    /// <param name="endpoints">The route builder.</param>
    /// <param name="pattern">The path of the MCP endpoint.</param>
    /// <returns>The builder of the MCP endpoint.</returns>
    /// <exception cref="InvalidOperationException">The scheduler or the MCP server is not registered.</exception>
    public static IEndpointConventionBuilder MapCronSchedulerMcp(
        this IEndpointRouteBuilder endpoints,
        string pattern = "/mcp/cronscheduler")
    {
        if (endpoints == null)
        {
            throw new ArgumentNullException(nameof(endpoints));
        }

        if (pattern == null)
        {
            throw new ArgumentNullException(nameof(pattern));
        }

        if (!endpoints.ServiceProvider.GetRequiredService<IServiceProviderIsService>().IsService(typeof(ISchedulerMonitor)))
        {
            throw new InvalidOperationException("Call services.AddScheduler() before MapCronSchedulerMcp().");
        }

        var group = endpoints.MapGroup(pattern);
        group.MapMcp(string.Empty);

        // runs after every other convention, so it wraps whatever the endpoint ends up executing.
        ((IEndpointConventionBuilder)group).Finally(Guard);

        return group;
    }

    private static void Guard(EndpointBuilder builder)
    {
        var next = builder.RequestDelegate
            ?? throw new InvalidOperationException("The MCP endpoint has no request delegate to protect.");

        builder.RequestDelegate = async context =>
        {
            if (!await EndpointAuthorizationGuard.AuthorizeAsync(context, MissingPolicyMessage))
            {
                return;
            }

            // the SDK throws on any other body, which the server answers with 500.
            if (HttpMethods.IsPost(context.Request.Method) && !HasReadableJson(context.Request))
            {
                context.Response.StatusCode = StatusCodes.Status415UnsupportedMediaType;
                return;
            }

            await next(context);
        };
    }

    private static bool HasReadableJson(HttpRequest request)
    {
        if (!request.HasJsonContentType() || !MediaTypeHeaderValue.TryParse(request.ContentType, out var type))
        {
            return false;
        }

        try
        {
            return !type.Charset.HasValue || type.Encoding != null;
        }
        catch (NotSupportedException)
        {
            return false;
        }
    }
}
