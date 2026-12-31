using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Net.Http.Headers;

namespace CronScheduler.Dashboard.Internal;

/// <summary>
/// The UI files embedded in the assembly.
/// </summary>
internal static class DashboardAssets
{
    private const string Prefix = "CronScheduler.Dashboard.Assets.";
    private const string BasePlaceholder = "{{BASE}}";

    private static readonly string Index = Encoding.UTF8.GetString(Load("index.html"));

    private static readonly Dictionary<string, Asset> Files = new[]
    {
        Create("app.js", "text/javascript; charset=utf-8"),
        Create("app.css", "text/css; charset=utf-8")
    }.ToDictionary(a => a.Name, StringComparer.Ordinal);

    public static Task WriteIndexAsync(HttpContext context)
    {
        var request = context.Request;

        // without the trailing slash relative URLs would resolve against the parent path.
        if (request.Path.Value?.EndsWith('/') != true && GetRelativeRedirect(context) is string location)
        {
            context.Response.Redirect(location);

            return Task.CompletedTask;
        }

        // exactly one leading slash: "//host/..." would be a scheme-relative URL.
        var baseHref = "/" + (request.PathBase.Add(request.Path).ToUriComponent().TrimEnd('/') + "/").TrimStart('/');

        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.Headers.CacheControl = "no-store";

        return context.Response.WriteAsync(
            Index.Replace(BasePlaceholder, HtmlEncoder.Default.Encode(baseHref), StringComparison.Ordinal),
            context.RequestAborted);
    }

    public static async Task WriteAssetAsync(HttpContext context)
    {
        if (context.Request.RouteValues["file"] is not string file || !Files.TryGetValue(file, out var asset))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;

            return;
        }

        var response = context.Response;
        response.Headers.ETag = asset.ETag.ToString();
        response.Headers.CacheControl = "private, no-cache";

        if (context.Request.GetTypedHeaders().IfNoneMatch.Any(
            tag => tag.Equals(EntityTagHeaderValue.Any) || tag.Compare(asset.ETag, useStrongComparison: false)))
        {
            response.StatusCode = StatusCodes.Status304NotModified;

            return;
        }

        response.ContentType = asset.ContentType;
        response.ContentLength = asset.Content.Length;
        await response.Body.WriteAsync(asset.Content, context.RequestAborted);
    }

    /// <summary>
    /// Builds the trailing slash redirect from the configured route only, so no request data reaches the header.
    /// A root or parameterized last segment has no such redirect; the base href of the page covers it.
    /// </summary>
    private static string? GetRelativeRedirect(HttpContext context)
    {
        if (context.GetEndpoint() is RouteEndpoint { RoutePattern.PathSegments: [.., { Parts: [RoutePatternLiteralPart literal] }] })
        {
            return Uri.EscapeDataString(literal.Content) + "/";
        }

        return null;
    }

    private static Asset Create(string name, string contentType)
    {
        var content = Load(name);
        var etag = new EntityTagHeaderValue($"\"{Convert.ToHexString(SHA256.HashData(content))}\"");

        return new Asset(name, contentType, content, etag);
    }

    private static byte[] Load(string name)
    {
        using var stream = typeof(DashboardAssets).Assembly.GetManifestResourceStream(Prefix + name)
            ?? throw new InvalidOperationException($"The embedded file '{name}' is missing.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);

        return buffer.ToArray();
    }

    private sealed record Asset(string Name, string ContentType, byte[] Content, EntityTagHeaderValue ETag);
}
