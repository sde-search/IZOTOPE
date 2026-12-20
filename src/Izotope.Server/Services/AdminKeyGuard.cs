using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;

namespace Izotope.Server.Services;

/// <summary>
/// Проверка админ-ключа (<c>X-Admin-Key</c> или Bearer) вынесена из фичи Admin,
/// чтобы админ-инструменты в других фичах не ссылались на Features.Admin.
/// </summary>
public static class AdminKeyGuard
{
    public const string AdminKeyEnv = "IZOTOPE_ADMIN_KEY";

    /// <summary>Проверка с ключом из переменной окружения сервера.</summary>
    public static IResult? Authorize(HttpRequest request) =>
        AuthorizeWithKey(request, Environment.GetEnvironmentVariable(AdminKeyEnv));

    /// <summary>Проверка X-Admin-Key (или Bearer) с заданным ожидаемым ключом; вынесена для тестов.</summary>
    public static IResult? AuthorizeWithKey(HttpRequest request, string? expected)
    {
        if (string.IsNullOrWhiteSpace(expected))
            return Results.Json(new { error = "Администрирование не настроено (нет IZOTOPE_ADMIN_KEY)." }, statusCode: StatusCodes.Status503ServiceUnavailable);

        var provided = request.Headers["X-Admin-Key"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(provided))
        {
            var auth = request.Headers.Authorization.FirstOrDefault();
            if (auth != null && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                provided = auth["Bearer ".Length..].Trim();
        }
        if (string.IsNullOrWhiteSpace(provided))
            return Results.Unauthorized();

        var a = SHA256.HashData(Encoding.UTF8.GetBytes(provided));
        var b = SHA256.HashData(Encoding.UTF8.GetBytes(expected));
        if (!CryptographicOperations.FixedTimeEquals(a, b))
            return Results.Unauthorized();
        return null;
    }

    /// <summary>true, если запрос содержит валидный админ-ключ.</summary>
    public static bool IsAuthorized(HttpRequest request) => Authorize(request) == null;
}
