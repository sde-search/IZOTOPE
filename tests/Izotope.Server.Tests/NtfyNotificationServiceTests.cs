using System.Net;
using System.Text;
using Izotope.Server.Services;

namespace Izotope.Server.Tests;

public sealed class NtfyNotificationServiceTests
{
    private sealed class CapturingHandler : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public string? Body { get; private set; }
        public string? ContentType { get; private set; }
        public int Calls { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Request = request;
            if (request.Content is not null)
            {
                Body = await request.Content.ReadAsStringAsync(cancellationToken);
                ContentType = request.Content.Headers.ContentType?.MediaType;
            }
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => throw new HttpRequestException("network down");
    }

    [Fact]
    public async Task NotifyAsync_posts_message_to_target_url()
    {
        var handler = new CapturingHandler();
        using var service = new NtfyNotificationService(new NotificationOptions(), handler);

        await service.NotifyAsync("Мир пересобран");

        Assert.Equal(1, handler.Calls);
        Assert.Equal(HttpMethod.Post, handler.Request!.Method);
        Assert.Equal("https://ntfy.sh/izotope", handler.Request.RequestUri!.ToString());
        Assert.Equal("Мир пересобран", handler.Body);
        Assert.Equal("text/plain", handler.ContentType);
    }

    [Fact]
    public async Task NotifyAsync_skips_request_when_disabled()
    {
        var handler = new CapturingHandler();
        using var service = new NtfyNotificationService(new NotificationOptions { Enabled = false }, handler);

        await service.NotifyAsync("сообщение");

        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task NotifyAsync_does_not_throw_on_network_error()
    {
        using var service = new NtfyNotificationService(new NotificationOptions(), new ThrowingHandler());

        var ex = await Record.ExceptionAsync(() => service.NotifyAsync("сообщение"));

        Assert.Null(ex);
    }
}
