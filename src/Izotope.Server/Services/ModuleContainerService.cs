using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Icons;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Izotope.Server.Realtime;

namespace Izotope.Server.Services;

/// <summary>
/// Публичные контейнеры: сброс своего контейнера из трюма корабля и обмен
/// грузом с публичным контейнером в радиусе взаимодействия. OwnedEntityRules
/// не ослабляется: публичность строго по state["cargo.container"].public=true.
/// </summary>
public sealed partial class ModuleContainerService
{
    private readonly WorldRepository? _world;
    private readonly EntityCommandGate? _gate;
    private readonly ILedgerService? _ledger;
    private readonly PropertyFileStore? _properties;
    private readonly ShipStatsProvider? _shipStats;
    private readonly PlayerDiscoveryRepository? _discovery;
    private readonly PlayerEventRepository? _events;
    private readonly IRealtimeBuffer? _realtime;
    private readonly SpatialGrid? _grid;
    private readonly TurnStateRepository? _turns;
    private readonly NavigationRepository? _navigation;
    private readonly GlyphCodec? _codec;

    public ModuleContainerService(
        WorldRepository? world = null,
        EntityCommandGate? gate = null,
        ILedgerService? ledger = null,
        PropertyFileStore? properties = null,
        ShipStatsProvider? shipStats = null,
        PlayerDiscoveryRepository? discovery = null,
        PlayerEventRepository? events = null,
        IRealtimeBuffer? realtime = null,
        SpatialGrid? grid = null,
        TurnStateRepository? turns = null,
        NavigationRepository? navigation = null,
        GlyphCodec? codec = null)
    {
        _world = world;
        _gate = gate;
        _ledger = ledger;
        _properties = properties;
        _shipStats = shipStats;
        _discovery = discovery;
        _events = events;
        _realtime = realtime;
        _grid = grid;
        _turns = turns;
        _navigation = navigation;
        _codec = codec;
    }

    public sealed record JettisonItem(string LedgerId, string Amount);

    public sealed record TransferredLine(uint LedgerId, string Name, UInt128 Amount);

    public sealed record JettisonResult(
        int StatusCode,
        string? Error = null,
        string? Code = null,
        long ShipId = 0,
        long ContainerId = 0,
        string ContainerName = "",
        string Glyph = "",
        IReadOnlyList<TransferredLine>? Transferred = null,
        UInt128 ContainerUsed = default,
        UInt128 ContainerCapacity = default,
        UInt128 ShipUsed = default,
        bool ShipOverCapacity = false,
        string? Distance = null,
        string? MaxDistance = null,
        string? Need = null,
        string? Free = null,
        string? Available = null);

    public sealed record TransferResult(
        int StatusCode,
        string? Error = null,
        string? Code = null,
        long ShipId = 0,
        long ContainerId = 0,
        string Action = "",
        uint LedgerId = 0,
        UInt128 Amount = default,
        UInt128 ContainerUsed = default,
        UInt128 ContainerCapacity = default,
        UInt128 ShipUsed = default,
        UInt128 ShipCapacity = default,
        bool ShipOverCapacity = false,
        string? Distance = null,
        string? MaxDistance = null,
        string? Need = null,
        string? Free = null,
        string? Available = null);

    private sealed record StacksInfo(
        IReadOnlyList<CargoStack> Stacks,
        IReadOnlyDictionary<LedgerId, UInt128> Balances,
        IReadOnlyDictionary<LedgerId, UInt128> Installed,
        UInt128 Used,
        UInt128 Capacity);

    private static string NameOf(WorldEntityRecord entity) =>
        string.IsNullOrWhiteSpace(entity.DisplayName)
            ? entity.BlueprintId ?? entity.TemplateName
            : entity.DisplayName.Trim();
}
