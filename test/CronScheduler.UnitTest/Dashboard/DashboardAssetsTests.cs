using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

using CronScheduler.Dashboard;

using Xunit;

namespace CronScheduler.UnitTest.Dashboard;

public class DashboardAssetsTests
{
    [Fact]
    public async Task Bare_pattern_redirects_to_the_trailing_slash()
    {
        await using var host = await DashboardTestHost.StartAsync(new() { PathBase = "/app" });

        using var response = await host.GetAsync("/cron");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("cron/", response.Headers.Location!.OriginalString);
        Assert.Equal("/app/cron/", new Uri(new Uri("http://localhost/app/cron"), response.Headers.Location).AbsolutePath);
    }

    [Fact]
    public async Task Redirect_takes_nothing_from_the_request()
    {
        await using var host = await DashboardTestHost.StartAsync(new() { PathBase = "//evil.example" });

        using var response = await host.GetAsync("/cron?next=//evil.example");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.DoesNotContain("evil.example", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Pattern_with_a_parameter_last_segment_serves_the_index_without_redirect()
    {
        await using var host = await DashboardTestHost.StartAsync(new() { Pattern = "/admin/{tenant}" });

        using var response = await host.GetAsync("/admin/acme");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("<base href=\"/admin/acme/\">", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("", "/cron/")]
    [InlineData("/app", "/app/cron/")]
    [InlineData("/a\"<>b&'c", "/a%22%3C%3Eb&amp;&#x27;c/cron/")]
    public async Task Index_has_an_encoded_base_href(string pathBase, string expected)
    {
        await using var host = await DashboardTestHost.StartAsync(new() { PathBase = pathBase });

        using var response = await host.GetAsync("/cron/");
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal("text/html", response.Content.Headers.ContentType!.MediaType);
        Assert.Contains($"<base href=\"{expected}\">", html);
        Assert.DoesNotContain("{{BASE}}", html);
    }

    [Theory]
    [InlineData("//evil.example", "/evil.example/cron/")]
    [InlineData("///evil.example", "/evil.example/cron/")]
    public async Task Base_href_is_never_scheme_relative(string pathBase, string expected)
    {
        await using var host = await DashboardTestHost.StartAsync(new() { PathBase = pathBase });

        using var response = await host.GetAsync("/cron/");
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Contains($"<base href=\"{expected}\">", html);
    }

    [Fact]
    public async Task Dashboard_mapped_at_the_root_serves_the_index_assets_and_api()
    {
        await using var host = await DashboardTestHost.StartAsync(new() { Pattern = "/" });

        using var index = await host.GetAsync("/");
        using var script = await host.GetAsync("/assets/app.js");
        using var style = await host.GetAsync("/assets/app.css");
        var job = (await host.GetJsonAsync("/api/jobs")).EnumerateArray().Single();

        Assert.Equal(HttpStatusCode.OK, index.StatusCode);
        Assert.Contains("<base href=\"/\">", await index.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(HttpStatusCode.OK, script.StatusCode);
        Assert.Equal(HttpStatusCode.OK, style.StatusCode);
        Assert.Equal(DashboardTestHost.JobName, job.GetProperty("name").GetString());
    }

    [Theory]
    [InlineData("app.js", "text/javascript")]
    [InlineData("app.css", "text/css")]
    public async Task Assets_have_a_strong_etag_and_answer_304(string file, string contentType)
    {
        await using var host = await DashboardTestHost.StartAsync();

        using var first = await host.GetAsync("/cron/assets/" + file);

        Assert.Equal(contentType, first.Content.Headers.ContentType!.MediaType);
        Assert.False(first.Headers.ETag!.IsWeak);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/cron/assets/" + file);
        request.Headers.Add("X-Test-User", "1");
        request.Headers.IfNoneMatch.Add(first.Headers.ETag);
        using var second = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotModified, second.StatusCode);
        Assert.Empty(await second.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("nope.js")]
    [InlineData("index.html")]
    public async Task Unknown_asset_is_404(string file)
    {
        await using var host = await DashboardTestHost.StartAsync();

        using var response = await host.GetAsync("/cron/assets/" + file);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public void Script_uses_no_markup_or_evaluation_sinks()
    {
        using var stream = typeof(CronSchedulerDashboardOptions).Assembly.GetManifestResourceStream("CronScheduler.Dashboard.Assets.app.js");
        using var reader = new StreamReader(stream!);
        var script = reader.ReadToEnd();

        Assert.Contains("textContent", script);

        foreach (var forbidden in new[] { "innerHTML", "outerHTML", "insertAdjacentHTML", "document.write", "eval(" })
        {
            Assert.DoesNotContain(forbidden, script);
        }
    }
}
