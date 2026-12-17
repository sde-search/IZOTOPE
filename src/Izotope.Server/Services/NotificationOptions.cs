namespace Izotope.Server.Services;

/// <summary>Настройки ntfy-уведомлений сервера.</summary>
public sealed class NotificationOptions
{
    public bool Enabled { get; init; } = true;
    public string BaseUrl { get; init; } = "https://ntfy.sh";
    public string Topic { get; init; } = "izotope";

    public string TargetUrl
    {
        get
        {
            var baseUrl = (BaseUrl ?? string.Empty).TrimEnd('/');
            var topic = (Topic ?? string.Empty).Trim('/');
            return string.IsNullOrEmpty(topic) ? baseUrl : $"{baseUrl}/{topic}";
        }
    }
}
