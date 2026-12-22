using System.Net;
using System.Reflection;
using Izotope.Server.DI;
using Izotope.Server.Features.Icons;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Izotope.Server.Tests;

public sealed class IconsTests
{
    [Fact]
    public void Icons_endpoint_is_available_on_both_hosts()
    {
        var attr = typeof(IconsEndpoint)
            .GetMethod(nameof(IconsEndpoint.MapIconsEndpoints), BindingFlags.Public | BindingFlags.Static)!
            .GetCustomAttribute<EndpointMapAttribute>();
        Assert.NotNull(attr);
        Assert.Equal(EndpointHost.Both, attr!.Host);
    }

    [Fact]
    public void Portrait_renderer_is_deterministic_distinct_and_valid_png()
    {
        var a1 = PortraitRenderer.RenderPng(1001);
        var a2 = PortraitRenderer.RenderPng(1001);
        var b = PortraitRenderer.RenderPng(1002);

        Assert.Equal(a1, a2);
        Assert.NotEqual(a1, b);
        Assert.True(a1.Length > 200, $"portrait too small: {a1.Length}");
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, a1[..8]);
        // IHDR: width/height big-endian at 16..23
        var width = (a1[16] << 24) | (a1[17] << 16) | (a1[18] << 8) | a1[19];
        var height = (a1[20] << 24) | (a1[21] << 16) | (a1[22] << 8) | a1[23];
        Assert.Equal(64, width);
        Assert.Equal(64, height);
    }

    [Fact]
    public async Task Icon_and_portrait_endpoints_return_valid_pngs()
    {
        WebApplication? app = null;
        try
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ApplicationName = typeof(IconsEndpoint).Assembly.GetName().Name,
                EnvironmentName = "Production",
            });
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            app = builder.Build();
            app.MapIconsEndpoints();
            await app.StartAsync();

            var address = app.Services.GetRequiredService<IServer>()
                .Features.Get<IServerAddressesFeature>()!.Addresses.First();
            using var client = new HttpClient { BaseAddress = new Uri(address) };

            var portrait = await client.GetAsync("/api/player/1001/portrait");
            Assert.Equal(HttpStatusCode.OK, portrait.StatusCode);
            Assert.Equal("image/png", portrait.Content.Headers.ContentType?.MediaType);
            var portraitBytes = await portrait.Content.ReadAsByteArrayAsync();
            Assert.True(portraitBytes.Length > 200);
            Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, portraitBytes[..4]);

            var defaultPortrait = await client.GetAsync("/api/player/portrait");
            Assert.Equal(HttpStatusCode.OK, defaultPortrait.StatusCode);
            Assert.True((await defaultPortrait.Content.ReadAsByteArrayAsync()).Length > 200);

            var substance = await client.GetAsync("/api/icons/substance/101");
            Assert.Equal(HttpStatusCode.OK, substance.StatusCode);
            Assert.Equal("image/png", substance.Content.Headers.ContentType?.MediaType);
            Assert.True((await substance.Content.ReadAsByteArrayAsync()).Length > 200);

            var legacyIcon = await client.GetAsync("/api/icon/-101");
            Assert.Equal(HttpStatusCode.OK, legacyIcon.StatusCode);
            Assert.Equal("image/png", legacyIcon.Content.Headers.ContentType?.MediaType);
            Assert.True((await legacyIcon.Content.ReadAsByteArrayAsync()).Length > 200);
        }
        finally
        {
            if (app != null)
            {
                await app.StopAsync();
                await app.DisposeAsync();
            }
        }
    }
}
