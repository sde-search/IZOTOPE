using Izotope.Server.DI;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Services;

/// <summary>
/// SPA-раздача нового клиента /app/: статика идёт через UseStaticFiles,
/// fallback отдаёт index.html только для путей БЕЗ расширения файла.
/// </summary>
public static class WebClientSpa
{
    public const string IndexFile = "app/index.html";

    /// <summary>
    /// Fallback только для не-файловых путей: /app/assets/missing.js не матчится
    /// и получает 404, а /app/deep/route — 200 text/html.
    /// </summary>
    public const string NonFilePathPattern = "/app/{*path:nonfile}";

    [EndpointMapIgnore]
    public static IEndpointRouteBuilder MapWebClientSpa(this IEndpointRouteBuilder app)
    {
        app.MapFallbackToFile(NonFilePathPattern, IndexFile, StaticFileCachePolicy.Options);
        return app;
    }
}
