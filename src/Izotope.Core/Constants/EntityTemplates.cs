namespace Izotope.Core.Constants;

/// <summary>
/// Единый реестр имён шаблонов сущностей и их возможностей.
/// Новые типы сущностей (Station, TradeShuttle, Civilization, CloneVat) регистрируются здесь,
/// без разбросанного хардкода строк по всему решению.
/// </summary>
public static class EntityTemplates
{
    public const string Star        = "Star";
    public const string RockyPlanet = "RockyPlanet";
    public const string GasPlanet   = "GasPlanet";
    public const string PlayerShip  = "PlayerShip";
    public const string Planet      = "Planet";
    public const string Ship        = "Ship";
    public const string Custom      = "Custom";
    public const string Container   = "Container";
    public const string Base        = "Base";
    public const string ShipModule  = "ShipModule";
    // Issue #83: шаблон NPC-цивилизации (без массы/счетов/игрока-владельца).
    // Issue #84: отображение Civilization/MapKindCivilization=5 в legacy map.js и WebClient-радаре/Атласе/подписях,
    // а также портретный маршрут отложены в NPC-2/NPC-7 (защита от добычи уже в NPC-1).
    public const string Civilization = "Civilization";

    public const byte MapKindStar        = 0;
    public const byte MapKindRockyPlanet = 1;
    public const byte MapKindGasPlanet   = 2;
    public const byte MapKindPlayerShip  = 3;
    public const byte MapKindBuiltObject = 4;
    public const byte MapKindCivilization = 5;
    public const byte MapKindOther       = 255;

    private static readonly Dictionary<string, EntityCapabilities> CapabilitiesMap = new(StringComparer.Ordinal)
    {
        [Star]        = EntityCapabilities.IsVisibleOnMap | EntityCapabilities.IsStarSource | EntityCapabilities.IsExtractable,
        [RockyPlanet] = EntityCapabilities.IsVisibleOnMap | EntityCapabilities.IsExtractable,
        [GasPlanet]   = EntityCapabilities.IsVisibleOnMap | EntityCapabilities.IsExtractable,
        [PlayerShip]  = EntityCapabilities.IsVisibleOnMap | EntityCapabilities.CanMove | EntityCapabilities.HasAntenna | EntityCapabilities.CanReceiveChat,
        [Planet]      = EntityCapabilities.IsVisibleOnMap | EntityCapabilities.IsExtractable,
        [Ship]        = EntityCapabilities.IsVisibleOnMap | EntityCapabilities.CanMove | EntityCapabilities.HasAntenna | EntityCapabilities.CanReceiveChat,
        [Base]        = EntityCapabilities.IsVisibleOnMap | EntityCapabilities.IsExtractable,
        [ShipModule]  = EntityCapabilities.IsVisibleOnMap,
        [Civilization] = EntityCapabilities.IsVisibleOnMap,
    };

    public static EntityCapabilities GetCapabilities(string templateName) =>
        CapabilitiesMap.GetValueOrDefault(templateName, EntityCapabilities.None);

    public static bool HasCapability(string templateName, EntityCapabilities capability) =>
        (GetCapabilities(templateName) & capability) == capability;

    public static byte GetMapKind(string templateName) => templateName switch
    {
        Star        => MapKindStar,
        RockyPlanet => MapKindRockyPlanet,
        GasPlanet   => MapKindGasPlanet,
        Planet      => MapKindRockyPlanet,
        Ship        => MapKindPlayerShip,
        PlayerShip or Base or ShipModule => MapKindBuiltObject,
        Civilization => MapKindCivilization,
        _           => MapKindOther,
    };

    public static string? FromMapKind(byte kind) => kind switch
    {
        MapKindStar        => Star,
        MapKindRockyPlanet => RockyPlanet,
        MapKindGasPlanet   => GasPlanet,
        MapKindPlayerShip  => PlayerShip,
        MapKindBuiltObject => PlayerShip,
        MapKindCivilization => Civilization,
        _                  => null,
    };
}
