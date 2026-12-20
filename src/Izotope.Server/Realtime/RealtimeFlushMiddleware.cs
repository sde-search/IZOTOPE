namespace Izotope.Server.Realtime;

/// <summary>
/// После успешного HTTP-ответа 2xx сбрасывает накопленные Real-Time события;
/// при ошибке или не-2xx очищает буфер. Ошибки SignalR не ломают HTTP-ответ.
/// </summary>
public sealed class RealtimeFlushMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<RealtimeFlushMiddleware> _logger;

    public RealtimeFlushMiddleware(
        RequestDelegate next,
        ILogger<RealtimeFlushMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(
        HttpContext context,
        IRealtimeBuffer buffer,
        IRealtimeDispatcher dispatcher)
    {
        var idempotencyKey = context.Request.Headers["Idempotency-Key"].FirstOrDefault();
        buffer.SetCausationId(string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim());

        try
        {
            await _next(context);
        }
        catch
        {
            buffer.Clear();
            throw;
        }

        if (context.Response.StatusCode is < 200 or >= 300)
        {
            buffer.Clear();
            return;
        }

        var events = buffer.Drain();
        if (events.Count == 0)
            return;

        try
        {
            await dispatcher.DispatchAsync(events, context.RequestAborted);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Realtime dispatch failed for {Method} {Path}",
                context.Request.Method, context.Request.Path);
        }
    }
}
