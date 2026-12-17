using System.Net.Http;
using System.Text;

namespace Izotope.Server.Services;

/// <summary>Отправка уведомлений в ntfy через HTTP POST. Ошибки сети не роняют сервер.</summary>
public sealed class NtfyNotificationService : INotificationService, IDisposable
{
    private readonly NotificationOptions _options;
    private readonly HttpClient _httpClient;

    public NtfyNotificationService(NotificationOptions options, HttpMessageHandler? handler = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _httpClient = handler is null ? new HttpClient() : new HttpClient(handler);
        _httpClient.Timeout = TimeSpan.FromSeconds(5);
    }

    public async Task NotifyAsync(string message, CancellationToken ct = default)
    {
        if (!_options.Enabled || string.IsNullOrWhiteSpace(message))
            return;

        try
        {
            using var content = new StringContent(message, Encoding.UTF8, "text/plain");
            using var response = await _httpClient.PostAsync(_options.TargetUrl, content, ct).ConfigureAwait(false);
        }
        catch
        {
            // Уведомление — побочный канал: игровой процесс не должен падать из-за сети.
        }
    }

    public void Dispose() => _httpClient.Dispose();
}
