using System.Globalization;

namespace Izotope.Server.Realtime;

/// <summary>Помощники имён SignalR-групп и stream-идентификаторов.</summary>
public static class RealtimeStreams
{
    public const string WorldClock = "world:clock";

    public static string Player(long playerId) =>
        "player:" + playerId.ToString(CultureInfo.InvariantCulture);

    public static string Entity(long entityId) =>
        "entity:" + entityId.ToString(CultureInfo.InvariantCulture);
}
