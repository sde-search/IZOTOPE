using Izotope.Server.Realtime;
using Microsoft.AspNetCore.Http;

namespace Izotope.Server.Tests;

public class RealtimeFlushMiddlewareTests
{
    private sealed class CaptureDispatcher : IRealtimeDispatcher
    {
        public List<PendingRealtimeEvent> Events { get; } = [];
        public int Calls { get; private set; }

        public Task DispatchAsync(IReadOnlyList<PendingRealtimeEvent> events, CancellationToken ct = default)
        {
            Calls++;
            Events.AddRange(events);
            return Task.CompletedTask;
        }

        public Task DispatchTickBundleAsync(
            TickBundleMeta meta,
            IReadOnlyList<PendingRealtimeEvent> events,
            CancellationToken ct = default) => Task.CompletedTask;
    }

    private static async Task Invoke(
        DefaultHttpContext context,
        RealtimeBuffer buffer,
        CaptureDispatcher dispatcher,
        RequestDelegate next)
    {
        var middleware = new RealtimeFlushMiddleware(next, Microsoft.Extensions.Logging.Abstractions.NullLogger<RealtimeFlushMiddleware>.Instance);
        await middleware.InvokeAsync(context, buffer, dispatcher);
    }

    [Fact]
    public async Task Successful_2xx_flushes_events_with_causation_id()
    {
        var context = new DefaultHttpContext();
        context.Request.Method = "POST";
        context.Request.Headers["Idempotency-Key"] = "cmd-1";
        context.Response.StatusCode = 200;
        var buffer = new RealtimeBuffer();
        var dispatcher = new CaptureDispatcher();

        await Invoke(context, buffer, dispatcher, _ =>
        {
            buffer.Enqueue("entity:10", 5, RealtimeEventTypes.FuelUpdated, new { fill = "10" });
            return Task.CompletedTask;
        });

        Assert.Equal(1, dispatcher.Calls);
        var item = Assert.Single(dispatcher.Events);
        Assert.Equal("cmd-1", item.CausationId);
        Assert.Equal("entity:10", item.Stream);
        Assert.Empty(buffer.Drain());
    }

    [Theory]
    [InlineData(400)]
    [InlineData(409)]
    public async Task Non_2xx_clears_buffer_and_does_not_dispatch(int statusCode)
    {
        var context = new DefaultHttpContext();
        context.Response.StatusCode = statusCode;
        var buffer = new RealtimeBuffer();
        var dispatcher = new CaptureDispatcher();

        await Invoke(context, buffer, dispatcher, _ =>
        {
            buffer.Enqueue("entity:10", 5, RealtimeEventTypes.FuelUpdated, new { fill = "10" });
            return Task.CompletedTask;
        });

        Assert.Equal(0, dispatcher.Calls);
        Assert.Empty(buffer.Drain());
    }

    [Fact]
    public async Task Exception_clears_buffer_and_rethrows_without_dispatch()
    {
        var context = new DefaultHttpContext();
        var buffer = new RealtimeBuffer();
        var dispatcher = new CaptureDispatcher();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Invoke(context, buffer, dispatcher, _ =>
            {
                buffer.Enqueue("entity:10", 5, RealtimeEventTypes.FuelUpdated, new { fill = "10" });
                throw new InvalidOperationException("boom");
            }));

        Assert.Equal(0, dispatcher.Calls);
        Assert.Empty(buffer.Drain());
    }
}
