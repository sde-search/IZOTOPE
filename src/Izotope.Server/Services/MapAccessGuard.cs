using Izotope.Server.Models;
using Microsoft.AspNetCore.Http;

namespace Izotope.Server.Services;

/// <summary>
/// Доступ к пространственной карте: админ-ключ или аутентифицированный игрок.
/// </summary>
public static class MapAccessGuard
{
    public static IResult? Authorize(HttpContext http)
    {
        if (AdminKeyGuard.IsAuthorized(http.Request))
            return null;
        if (http.Items["Player"] is AuthenticatedPlayer)
            return null;
        return Results.Unauthorized();
    }
}
