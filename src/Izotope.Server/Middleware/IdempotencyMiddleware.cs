using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Middleware;

/// <summary>
/// Персистентный Idempotency Middleware (PostgreSQL idempotency_keys).
/// Перехватывает любые мутирующие запросы (POST/PUT/PATCH) с заголовком Idempotency-Key,
/// возвращает кэшированный ответ при повторе и переживает перезапуск сервера.
/// </summary>
public sealed class IdempotencyMiddleware
{
    private readonly RequestDelegate _next;

    public IdempotencyMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, IdempotencyRepository? repo)
    {
        if (repo == null || !IsMutating(context.Request.Method))
        {
            await _next(context);
            return;
        }

        var key = context.Request.Headers["Idempotency-Key"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(key))
        {
            await _next(context);
            return;
        }

        var scopedKey = $"{context.Request.Method}:{context.Request.Path}:{key.Trim()}";
        var cached = await repo.TryGetAsync(scopedKey, context.RequestAborted);
        if (cached.HasValue)
        {
            context.Response.StatusCode = cached.Value.StatusCode;
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.WriteAsync(cached.Value.Body, context.RequestAborted);
            return;
        }

        var originalBody = context.Response.Body;
        await using var buffer = new MemoryStream();
        context.Response.Body = buffer;

        try
        {
            await _next(context);

            buffer.Position = 0;
            var bodyText = await new StreamReader(buffer).ReadToEndAsync(context.RequestAborted);

            if (context.Response.StatusCode < 500)
                await repo.SaveAsync(scopedKey, context.Response.StatusCode, bodyText, context.RequestAborted);

            buffer.Position = 0;
            await buffer.CopyToAsync(originalBody, context.RequestAborted);
        }
        finally
        {
            context.Response.Body = originalBody;
        }
    }

    private static bool IsMutating(string method) =>
        HttpMethods.IsPost(method) || HttpMethods.IsPut(method) || HttpMethods.IsPatch(method);
}
