using Izotope.Server.Features.Admin;
using Microsoft.AspNetCore.Http;

namespace Izotope.Server.Tests;

public class AdminPageRedirectTests
{
    [Theory]
    [InlineData(7777)]
    [InlineData(7778)]
    [InlineData(5181)]
    public void Redirects_admin_page_from_non_canonical_ports(int port)
    {
        var host = new HostString("192.168.1.105", port);
        var ok = AdminPageRedirect.TryBuildRedirect("GET", new PathString("/admin.html"), host, out var location);

        Assert.True(ok);
        Assert.Equal("http://192.168.1.105:5180/admin.html", location);
    }

    [Fact]
    public void Redirects_localhost_to_5180()
    {
        var host = new HostString("localhost", 7778);
        var ok = AdminPageRedirect.TryBuildRedirect("GET", new PathString("/admin.html"), host, out var location);

        Assert.True(ok);
        Assert.Equal("http://localhost:5180/admin.html", location);
    }

    [Fact]
    public void Serves_admin_page_on_canonical_port()
    {
        var host = new HostString("localhost", 5180);
        var ok = AdminPageRedirect.TryBuildRedirect("GET", new PathString("/admin.html"), host, out var location);

        Assert.False(ok);
        Assert.Equal(string.Empty, location);
    }

    [Theory]
    [InlineData(7777)]
    [InlineData(7778)]
    [InlineData(5181)]
    public void Redirects_logs_page_from_non_canonical_ports(int port)
    {
        var host = new HostString("192.168.1.105", port);
        var ok = AdminPageRedirect.TryBuildRedirect("GET", new PathString("/logs.html"), host, out var location);

        Assert.True(ok);
        Assert.Equal("http://192.168.1.105:5180/logs.html", location);
    }

    [Fact]
    public void Serves_logs_page_on_canonical_port()
    {
        var host = new HostString("localhost", 5180);
        var ok = AdminPageRedirect.TryBuildRedirect("GET", new PathString("/logs.html"), host, out var location);

        Assert.False(ok);
        Assert.Equal(string.Empty, location);
    }

    [Fact]
    public void Ignores_other_paths_and_non_get_methods()
    {
        var host = new HostString("localhost", 7777);
        Assert.False(AdminPageRedirect.TryBuildRedirect("GET", new PathString("/index.html"), host, out _));
        Assert.False(AdminPageRedirect.TryBuildRedirect("POST", new PathString("/admin.html"), host, out _));
        Assert.False(AdminPageRedirect.TryBuildRedirect("POST", new PathString("/logs.html"), host, out _));
    }
}
