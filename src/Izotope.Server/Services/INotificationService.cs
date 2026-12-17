namespace Izotope.Server.Services;

/// <summary>Отправка внешних уведомлений о событиях сервера.</summary>
public interface INotificationService
{
    Task NotifyAsync(string message, CancellationToken ct = default);
}
