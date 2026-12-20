namespace Izotope.Server.Features.Admin;

/// <summary>Ответ генератора тестового ключа. Сырой ключ больше нигде не хранится.</summary>
public sealed record AdminTestKeyCreated(
    long PlayerId,
    string DisplayName,
    long ShipEntityId,
    string ApiKey,
    string KeyPrefix);
