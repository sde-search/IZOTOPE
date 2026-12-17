namespace Izotope.Server.Services;

/// <summary>Настройки уведомлений конкретного окружения (файл notifications.json).</summary>
public sealed class NotificationSettings
{
    public bool Enabled { get; init; } = true;
}
