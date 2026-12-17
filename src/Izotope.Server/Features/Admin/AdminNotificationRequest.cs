namespace Izotope.Server.Features.Admin;

/// <summary>Запрос переключателей ntfy-уведомлений для test и prod.</summary>
public sealed class AdminNotificationRequest
{
    public bool? Test { get; set; }
    public bool? Prod { get; set; }
}
