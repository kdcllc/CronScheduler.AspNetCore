using System;
using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CronSchedulerDashboardSample.Auth;

/// <summary>
/// Demo only: signs in <c>demo-admin</c> without credentials, and only for a loopback connection in Development
/// that carries no forwarding header.
/// Replace it with your own authentication scheme.
/// </summary>
public sealed class DemoAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "Demo";

    public const string AdminRole = "CronAdmin";

    // a proxy makes remote callers look like loopback; X-Original-For is what forwarded-headers middleware leaves behind.
    private static readonly string[] ForwardingHeaders = ["X-Forwarded-For", "X-Forwarded-Host", "Forwarded", "X-Original-For", "X-Real-IP"];

    private readonly IHostEnvironment _environment;

    public DemoAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IHostEnvironment environment)
        : base(options, logger, encoder)
    {
        _environment = environment;
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var address = Context.Connection.RemoteIpAddress;

        if (!_environment.IsDevelopment()
            || address == null
            || !IPAddress.IsLoopback(address)
            || Array.Exists(ForwardingHeaders, Request.Headers.ContainsKey))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "demo-admin"), new Claim(ClaimTypes.Role, AdminRole)],
            SchemeName);

        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName);

        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
