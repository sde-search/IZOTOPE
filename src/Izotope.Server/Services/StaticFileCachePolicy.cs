using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Net.Http.Headers;

namespace Izotope.Server.Services;

/// <summary>
/// Статика без «слепого» кэша: HTML/JS/CSS/JSON браузер обязан перепроверять (ETag/Last-Modified),
/// чтобы после синхронизации test→prod интерфейс не отличался из-за старого кэша.
/// </summary>
public static class StaticFileCachePolicy
{
    public static StaticFileOptions Options => new()
    {
        OnPrepareResponse = Apply,
    };

    public static void Apply(StaticFileResponseContext context)
    {
        if (IsRevalidated(context.File.Name))
            context.Context.Response.Headers[HeaderNames.CacheControl] = "no-cache, must-revalidate";
    }

    public static bool IsRevalidated(string fileName)
    {
        var extension = Path.GetExtension(fileName);
        return extension.Equals(".html", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".js", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".css", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".json", StringComparison.OrdinalIgnoreCase);
    }
}
