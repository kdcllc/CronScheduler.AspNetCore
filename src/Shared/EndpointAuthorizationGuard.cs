using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CronScheduler.Internal;

/// <summary>
/// Fail-closed authorization for endpoints of the CronScheduler packages. It is enforced by the endpoint itself,
/// so a host without the authorization middleware, or without any policy, never serves a request.
/// </summary>
internal static class EndpointAuthorizationGuard
{
    private static readonly Action<ILogger, string, Exception?> LogMissingPolicy = LoggerMessage.Define<string>(
        LogLevel.Warning,
        new EventId(1, "MissingAuthorizationPolicy"),
        "{Message}");

    private static int _warned;

    /// <summary>
    /// Authorizes the request against the policy of the matched endpoint, or the fallback policy.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="missingPolicyMessage">The <c>403</c> body and log message when no policy protects the endpoint.</param>
    /// <returns><see langword="true"/> to serve the request; otherwise the response is already written.</returns>
    public static async Task<bool> AuthorizeAsync(HttpContext context, string missingPolicyMessage)
    {
        var endpoint = context.GetEndpoint();
        var provider = context.RequestServices.GetService<IAuthorizationPolicyProvider>();
        var evaluator = context.RequestServices.GetService<IPolicyEvaluator>();

        if (endpoint == null
            || provider == null
            || evaluator == null
            || endpoint.Metadata.GetMetadata<IAllowAnonymous>() != null)
        {
            return await DenyAsync(context, missingPolicyMessage);
        }

        var policy = await GetPolicyAsync(endpoint, provider);

        if (policy == null)
        {
            return await DenyAsync(context, missingPolicyMessage);
        }

        var authentication = await evaluator.AuthenticateAsync(policy, context);
        var result = await evaluator.AuthorizeAsync(policy, authentication, context, context);

        if (result.Succeeded)
        {
            return true;
        }

        var schemes = policy.AuthenticationSchemes;

        if (result.Forbidden)
        {
            if (schemes.Count == 0)
            {
                await context.ForbidAsync();
            }

            foreach (var scheme in schemes)
            {
                await context.ForbidAsync(scheme);
            }
        }
        else
        {
            if (schemes.Count == 0)
            {
                await context.ChallengeAsync();
            }

            foreach (var scheme in schemes)
            {
                await context.ChallengeAsync(scheme);
            }
        }

        return false;
    }

    private static async Task<AuthorizationPolicy?> GetPolicyAsync(Endpoint endpoint, IAuthorizationPolicyProvider provider)
    {
        var policy = await AuthorizationPolicy.CombineAsync(
            provider,
            endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(),
            endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>());

        policy ??= await provider.GetFallbackPolicyAsync();

        // requirement attributes only add to the policy, as in the authorization middleware.
        var requirements = endpoint.Metadata.GetOrderedMetadata<IAuthorizationRequirementData>()
            .SelectMany(data => data.GetRequirements())
            .ToArray();

        if (requirements.Length == 0)
        {
            return policy;
        }

        var extra = new AuthorizationPolicyBuilder().AddRequirements(requirements).Build();

        return policy == null ? extra : AuthorizationPolicy.Combine(policy, extra);
    }

    private static async Task<bool> DenyAsync(HttpContext context, string message)
    {
        if (Interlocked.Exchange(ref _warned, 1) == 0)
        {
            var logger = context.RequestServices.GetService<ILoggerFactory>()?.CreateLogger("CronScheduler.Authorization");

            if (logger != null)
            {
                LogMissingPolicy(logger, message, null);
            }
        }

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.ContentType = "text/plain";
        await context.Response.WriteAsync(message, context.RequestAborted);

        return false;
    }
}
