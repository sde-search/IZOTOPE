using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Net;
using Izotope.Server.DI;
using Izotope.Server.Services;

namespace Izotope.Server.Tests;

public sealed class WebClientSpaTests
{
    [Fact]
    public void Spa_fallback_is_not_auto_discovered_and_registered_twice()
    {
        var discovered = EndpointMapper.Discover(typeof(WebClientSpa).Assembly, EndpointHost.Game);
        Assert.DoesNotContain(discovered, method => method.Name == nameof(WebClientSpa.MapWebClientSpa));
    }

    [Fact]
    public async Task Spa_serves_js_with_javascript_mime_and_404_for_missing_asset()
    {
        var root = Path.Combine(Path.GetTempPath(), "izotope-spa-test-" + Guid.NewGuid().ToString("N"));
        var webRoot = Path.Combine(root, "wwwroot");
        var appDir = Path.Combine(webRoot, "app");
        var assetsDir = Path.Combine(appDir, "assets");
        Directory.CreateDirectory(assetsDir);
        await File.WriteAllTextAsync(
            Path.Combine(appDir, "index.html"),
            "<!doctype html><html><body><div id=\"root\"></div><script type=\"module\" crossorigin src=\"/app/assets/app.js\"></script></body></html>");
        await File.WriteAllTextAsync(
            Path.Combine(assetsDir, "app.js"),
            "export const ok = true;\n");
        await File.WriteAllTextAsync(
            Path.Combine(assetsDir, "app.css"),
            "body { color: #fff; }\n");

        WebApplication? app = null;
        try
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ApplicationName = typeof(WebClientSpa).Assembly.GetName().Name,
                ContentRootPath = root,
                WebRootPath = webRoot,
                EnvironmentName = "Production",
            });
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            app = builder.Build();
            app.UseDefaultFiles();
            app.UseStaticFiles(StaticFileCachePolicy.Options);
            app.MapWebClientSpa();
            await app.StartAsync();

            var addresses = app.Services
                .GetRequiredService<IServer>()
                .Features
                .Get<IServerAddressesFeature>()!
                .Addresses;
            using var client = new HttpClient { BaseAddress = new Uri(addresses.First()) };

            var rootResponse = await client.GetAsync("/app/");
            Assert.Equal(HttpStatusCode.OK, rootResponse.StatusCode);
            Assert.Equal("text/html", rootResponse.Content.Headers.ContentType?.MediaType);
            var indexHtml = await rootResponse.Content.ReadAsStringAsync();
            Assert.Contains("src=\"/app/assets/app.js\"", indexHtml);

            var jsResponse = await client.GetAsync("/app/assets/app.js");
            Assert.Equal(HttpStatusCode.OK, jsResponse.StatusCode);
            Assert.Contains("javascript", jsResponse.Content.Headers.ContentType?.MediaType ?? "");
            Assert.Contains("ok = true", await jsResponse.Content.ReadAsStringAsync());
            var cacheControl = string.Join(",", jsResponse.Headers.CacheControl?.ToString() ?? "");
            Assert.Contains("no-cache", cacheControl);
            Assert.Contains("must-revalidate", cacheControl);

            var cssResponse = await client.GetAsync("/app/assets/app.css");
            Assert.Equal(HttpStatusCode.OK, cssResponse.StatusCode);
            Assert.Equal("text/css", cssResponse.Content.Headers.ContentType?.MediaType);

            var deep = await client.GetAsync("/app/deep/route");
            Assert.Equal(HttpStatusCode.OK, deep.StatusCode);
            Assert.Equal("text/html", deep.Content.Headers.ContentType?.MediaType);

            var missing = await client.GetAsync("/app/assets/missing.js");
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
            Assert.NotEqual("text/html", missing.Content.Headers.ContentType?.MediaType);
            Assert.DoesNotContain("<!doctype html>", await missing.Content.ReadAsStringAsync());

            var noSlash = await client.GetAsync("/app");
            Assert.Equal(HttpStatusCode.OK, noSlash.StatusCode);
            Assert.Equal("text/html", noSlash.Content.Headers.ContentType?.MediaType);
        }
        finally
        {
            if (app != null)
            {
                await app.StopAsync();
                await app.DisposeAsync();
            }
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }
}
