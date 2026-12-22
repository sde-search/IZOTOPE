using System.Text.Json;
using Izotope.Server.Features.Materials;
using Microsoft.AspNetCore.Http;

namespace Izotope.Server.Tests;

public class DevWriteGuardTests
{
    [Theory]
    [InlineData("GET", "/api/dev/materials")]
    [InlineData("GET", "/api/dev/properties")]
    [InlineData("GET", "/api/dev/blueprints/bp_lab_1")]
    [InlineData("GET", "/api/dev/mechanics")]
    [InlineData("HEAD", "/api/dev/properties")]
    [InlineData("OPTIONS", "/api/dev/materials/101")]
    [InlineData("POST", "/api/dev/blueprints/preview")]
    [InlineData("POST", "/api/dev/mechanics/speed/calc")]
    [InlineData("post", "/api/dev/blueprints/preview/")]
    [InlineData("GET", "/api/dev/civilizations")]
    [InlineData("GET", "/api/dev/civilizations/civ_n_1")]
    public void Allows_reads_and_readonly_posts(string method, string path)
    {
        Assert.False(DevWriteGuard.IsBlocked(method, path));
    }

    [Theory]
    [InlineData("PUT", "/api/dev/materials/101")]
    [InlineData("DELETE", "/api/dev/materials/101")]
    [InlineData("PUT", "/api/dev/materials/101/name")]
    [InlineData("DELETE", "/api/dev/materials/101/name")]
    [InlineData("PUT", "/api/dev/recipes/101")]
    [InlineData("DELETE", "/api/dev/recipes/101")]
    [InlineData("PUT", "/api/dev/trait-axes/density")]
    [InlineData("DELETE", "/api/dev/trait-axes/density")]
    [InlineData("POST", "/api/dev/properties")]
    [InlineData("PUT", "/api/dev/properties/prop_n_1")]
    [InlineData("DELETE", "/api/dev/properties/prop_n_1")]
    [InlineData("POST", "/api/dev/properties/seed-examples")]
    [InlineData("POST", "/api/dev/properties/clear-all")]
    [InlineData("PUT", "/api/dev/blueprints")]
    [InlineData("DELETE", "/api/dev/blueprints/bp_lab_1")]
    [InlineData("PATCH", "/api/dev/blueprints")]
    [InlineData("POST", "/api/dev/materials/101")]
    [InlineData("POST", "/api/dev/civilizations")]
    [InlineData("PUT", "/api/dev/civilizations/civ_n_1")]
    [InlineData("DELETE", "/api/dev/civilizations/civ_n_1")]
    public void Blocks_mutations_on_dev_api(string method, string path)
    {
        Assert.True(DevWriteGuard.IsBlocked(method, path));
    }

    [Theory]
    [InlineData("PUT", "/api/dev")]
    [InlineData("POST", "/API/DEV/properties")]
    [InlineData("DELETE", "/api/dev/")]
    public void Blocks_dev_root_case_insensitively(string method, string path)
    {
        Assert.True(DevWriteGuard.IsBlocked(method, path));
    }

    [Theory]
    [InlineData("POST", "/api/admin/settings/test")]
    [InlineData("PUT", "/api/admin/notifications")]
    [InlineData("POST", "/api/glyphs/heading")]
    [InlineData("POST", "/api/mechanics/construction/execute")]
    [InlineData("POST", "/api/blueprints/install")]
    [InlineData("PUT", "/api/devtools/properties")]
    public void Does_not_touch_other_routes(string method, string path)
    {
        Assert.False(DevWriteGuard.IsBlocked(method, path));
    }

    [Fact]
    public async Task Middleware_returns_403_json_for_blocked_write()
    {
        var nextCalled = false;
        var middleware = new DevWriteGuard(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });
        var context = new DefaultHttpContext();
        context.Request.Method = "PUT";
        context.Request.Path = "/api/dev/properties/prop_n_1";
        context.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(context);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
        Assert.StartsWith("application/json", context.Response.ContentType);
        context.Response.Body.Position = 0;
        using var doc = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.Equal(
            "Запись в Data доступна только через конструктор (порты 5180/5181).",
            doc.RootElement.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Middleware_passes_allowed_read_and_preview()
    {
        var nextCalls = 0;
        var middleware = new DevWriteGuard(_ =>
        {
            nextCalls++;
            return Task.CompletedTask;
        });

        var get = new DefaultHttpContext();
        get.Request.Method = "GET";
        get.Request.Path = "/api/dev/materials";
        await middleware.InvokeAsync(get);

        var preview = new DefaultHttpContext();
        preview.Request.Method = "POST";
        preview.Request.Path = "/api/dev/blueprints/preview";
        await middleware.InvokeAsync(preview);

        var calc = new DefaultHttpContext();
        calc.Request.Method = "POST";
        calc.Request.Path = "/api/dev/mechanics/speed/calc";
        await middleware.InvokeAsync(calc);

        var other = new DefaultHttpContext();
        other.Request.Method = "POST";
        other.Request.Path = "/api/mechanics/construction/execute";
        await middleware.InvokeAsync(other);

        Assert.Equal(4, nextCalls);
        Assert.NotEqual(StatusCodes.Status403Forbidden, get.Response.StatusCode);
    }
}
