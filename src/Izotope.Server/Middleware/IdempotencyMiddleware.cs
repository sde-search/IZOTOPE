using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Middleware;

/// <summary>
/// Персистентный Idempotency Middleware (PostgreSQL idempotency_keys).
/// Перехватывает любые мутирующие запросы (POST/PUT/PATCH/DELETE) с заголовком Idempotency-Key,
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
        var reserved = await repo.TryReserveAsync(scopedKey, CancellationToken.None);
        if (!reserved)
        {
            var cached = await repo.TryGetAsync(scopedKey, context.RequestAborted);
            if (cached.HasValue && cached.Value.Status == "completed")
            {
                context.Response.StatusCode = cached.Value.StatusCode;
                context.Response.ContentType = "application/json; charset=utf-8";
                await context.Response.WriteAsync(cached.Value.Body, context.RequestAborted);
                return;
            }

            context.Response.StatusCode = StatusCodes.Status409Conflict;
            context.Response.Headers["Retry-After"] = "1";
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.WriteAsync(
                "{\"error\":\"Запрос с этим Idempotency-Key уже выполняется, повторите чуть позже\"}",
                context.RequestAborted);
            return;
        }

        var originalBody = context.Response.Body;
        await using var buffer = new MemoryStream();
        context.Response.Body = buffer;
        var completed = false;

        try
        {
            await _next(context);

            buffer.Position = 0;
            using var reader = new StreamReader(buffer, leaveOpen: true);
            var bodyText = await reader.ReadToEndAsync(CancellationToken.None);

            if (context.Response.StatusCode < 500)
            {
                await repo.CompleteAsync(scopedKey, context.Response.StatusCode, bodyText, CancellationToken.None);
                completed = true;
            }
            else
            {
                await repo.ReleaseAsync(scopedKey, CancellationToken.None);
            }

            if (!context.RequestAborted.IsCancellationRequested)
            {
                buffer.Position = 0;
                await buffer.CopyToAsync(originalBody, context.RequestAborted);
            }
        }
        catch
        {
            if (!completed)
                await repo.ReleaseAsync(scopedKey, CancellationToken.None);
            throw;
        }
        finally
        {
            context.Response.Body = originalBody;
        }
    }

    private static bool IsMutating(string method) =>
        HttpMethods.IsPost(method) || HttpMethods.IsPut(method)
        || HttpMethods.IsPatch(method) || HttpMethods.IsDelete(method);
}
