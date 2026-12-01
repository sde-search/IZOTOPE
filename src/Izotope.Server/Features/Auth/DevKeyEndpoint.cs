using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Izotope.Server.Features.Auth;

/// <summary>
/// Отдаёт ключ из .api_key, чтобы страница сама прошла обычный вход.
/// Игровые эндпоинты по-прежнему требуют Bearer.
/// </summary>
public static class DevKeyEndpoint
{
    public static IEndpointRouteBuilder MapDevKey(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/auth/dev-key", (IConfiguration config, IHostEnvironment env) =>
        {
            if (!config.GetValue("Auth:AutoLogin", false))
                return Results.NotFound();

            var key = DevKeyLocator.Read(env.ContentRootPath, AppContext.BaseDirectory, Directory.GetCurrentDirectory());
            if (string.IsNullOrWhiteSpace(key))
                return Results.NotFound();

            return Results.Ok(new DevKeyResponse(key));
        });

        return app;
    }
}
