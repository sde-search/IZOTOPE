using Izotope.Core.Constants;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Admin;

/// <summary>Публичный эндпоинт версии приложения: GET /api/version.</summary>
public static class VersionEndpoint
{
    public static IEndpointRouteBuilder MapVersionEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/version", () => Results.Ok(new
        {
            name = "IZOTOPE",
            version = AppVersion.Number,
            commit = AppVersion.Commit,
            commitShort = AppVersion.CommitShort,
            assemblyVersion = typeof(AppVersion).Assembly.GetName().Version?.ToString() ?? "0.0.0.0",
        }));

        return app;
    }
}
