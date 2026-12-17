using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Izotope.Server.Features.Admin;

/// <summary>
/// Единая страница администрирования живёт только на порту 5180.
/// На остальных портах GET/HEAD /admin.html перенаправляется на
/// http://&lt;hostname&gt;:5180/admin.html.
/// </summary>
public static class AdminPageRedirect
{
    public const int CanonicalPort = 5180;
    public const string AdminPath = "/admin.html";

    public static IApplicationBuilder UseSingleAdminPage(this IApplicationBuilder app)
    {
        return app.Use(async (context, next) =>
        {
            if (TryBuildRedirect(context.Request.Method, context.Request.Path, context.Request.Host, out var location))
            {
                context.Response.Redirect(location, permanent: false);
                return;
            }
            await next();
        });
    }

    public static bool TryBuildRedirect(string method, PathString path, HostString host, out string location)
    {
        location = string.Empty;
        if (!HttpMethods.IsGet(method) && !HttpMethods.IsHead(method))
            return false;
        if (!string.Equals(path.Value, AdminPath, StringComparison.OrdinalIgnoreCase))
            return false;
        if (host.Port == CanonicalPort)
            return false;

        var hostName = string.IsNullOrWhiteSpace(host.Host) ? "localhost" : host.Host;
        if (hostName.Contains(':', StringComparison.Ordinal) && !hostName.StartsWith('['))
            hostName = "[" + hostName + "]";
        location = $"http://{hostName}:{CanonicalPort}{AdminPath}";
        return true;
    }
}
