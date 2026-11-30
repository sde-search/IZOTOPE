using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;

namespace Izotope.Server.Features.Auth;

/// <summary>
/// Middleware аутентификации: читает заголовок Authorization: Bearer &lt;key&gt;,
/// вычисляет SHA-256, ищет активного игрока в PlayerRepository
/// и сохраняет AuthenticatedPlayer в HttpContext.Items["Player"].
/// </summary>
public sealed class AuthMiddleware
{
    private readonly RequestDelegate _next;

    public AuthMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, PlayerRepository playerRepo)
    {
        var authHeader = context.Request.Headers.Authorization.FirstOrDefault();

        if (authHeader != null && authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var rawKey = authHeader["Bearer ".Length..].Trim();

            if (!string.IsNullOrEmpty(rawKey))
            {
                var hash = ApiKeyHasher.HashSha256Hex(rawKey);
                var player = await playerRepo.FindActiveByKeyHashAsync(hash);

                if (player != null)
                {
                    context.Items["Player"] = new AuthenticatedPlayer
                    {
                        PlayerId = player.Id,
                        DisplayName = player.DisplayName,
                        ShipEntityId = player.ShipEntityId,
                        KeyPrefix = player.KeyPrefix,
                    };
                }
            }
        }

        await _next(context);
    }
}