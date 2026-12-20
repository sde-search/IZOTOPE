using Izotope.Server.Models;

namespace Izotope.Server.Realtime;

/// <summary>Проверки доступа GameHub, вынесенные для юнит-тестов.</summary>
public static class GameHubRules
{
    public static bool CanAccessEntity(AuthenticatedPlayer player, long entityId, long? controllerPlayerId) =>
        entityId == player.ShipEntityId || controllerPlayerId == player.PlayerId;
}
