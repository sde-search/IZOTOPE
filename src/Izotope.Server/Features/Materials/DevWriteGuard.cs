using Microsoft.AspNetCore.Http;

namespace Izotope.Server.Features.Materials;

/// <summary>
/// Защита Data/*.json на игровом сервере (порты 7777/7778): чтение и read-only POST
/// (превью чертежа, калькулятор скорости) разрешены, мутации /api/dev/* — только
/// через конструктор (порты 5180/5181). Остальные запросы проходят без изменений.
/// </summary>
public sealed class DevWriteGuard
{
    public const string ErrorMessage =
        "Запись в Data доступна только через конструктор (порты 5180/5181).";

    private const string DevPrefix = "/api/dev";
    private static readonly string[] ReadOnlyPostPaths =
    {
        "/api/dev/blueprints/preview",
        "/api/dev/mechanics/speed/calc",
    };

    private readonly RequestDelegate _next;

    public DevWriteGuard(RequestDelegate next)
    {
        _next = next;
    }

    public static bool IsBlocked(string method, string path)
    {
        if (!IsDevPath(path))
            return false;

        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method))
            return false;

        if (HttpMethods.IsPost(method))
        {
            var normalized = NormalizePath(path);
            foreach (var allowed in ReadOnlyPostPaths)
            {
                if (string.Equals(normalized, allowed, StringComparison.OrdinalIgnoreCase))
                    return false;
            }
        }

        return true;
    }

    private static bool IsDevPath(string path)
    {
        var normalized = NormalizePath(path);
        return string.Equals(normalized, DevPrefix, StringComparison.OrdinalIgnoreCase)
            || normalized.StartsWith(DevPrefix + "/", StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizePath(string path) =>
        string.IsNullOrEmpty(path) ? string.Empty : path.TrimEnd('/');

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        if (IsBlocked(context.Request.Method, path))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.WriteAsync("{\"error\":\"" + ErrorMessage + "\"}");
            return;
        }

        await _next(context);
    }
}
