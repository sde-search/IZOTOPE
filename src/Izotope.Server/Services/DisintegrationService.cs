using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Izotope.Server.Realtime;

namespace Izotope.Server.Services;

/// <summary>
/// Статус и управление механизмом «Расщепление» (216 Slag → 101 Protium в трюм):
/// свойство на корабле, смонтированный ShipModule или стационарный прибор с источником ≤ 5000.
/// </summary>
public sealed partial class DisintegrationService
{
    private readonly WorldRepository? _world;
    private readonly EntityCommandGate? _gate;
    private readonly ILedgerService? _ledger;
    private readonly PropertyFileStore? _properties;
    private readonly IWorldView? _worldView;
    private readonly MechanicRegistry? _mechanics;
    private readonly IRealtimeBuffer? _realtime;
    private readonly TurnStateRepository? _turns;
    private readonly ActiveEntityTracker? _tracker;
    private readonly PlayerEventRepository? _events;

    public DisintegrationService(
        WorldRepository? world = null,
        EntityCommandGate? gate = null,
        ILedgerService? ledger = null,
        PropertyFileStore? properties = null,
        IWorldView? worldView = null,
        MechanicRegistry? mechanics = null,
        IRealtimeBuffer? realtime = null,
        TurnStateRepository? turns = null,
        ActiveEntityTracker? tracker = null,
        PlayerEventRepository? events = null)
    {
        _world = world;
        _gate = gate;
        _ledger = ledger;
        _properties = properties;
        _worldView = worldView;
        _mechanics = mechanics;
        _realtime = realtime;
        _turns = turns;
        _tracker = tracker;
        _events = events;
    }

    public sealed record Outcome(
        int StatusCode,
        string? Error = null,
        string? Code = null,
        DisintegrationStatusDto? Status = null);

    private enum DeviceMode
    {
        None,
        Own,
        Mounted,
        Stationary,
    }

    private sealed record DeviceResolution(
        WorldEntityRecord? Device,
        DeviceMode Mode,
        GameProperty? Property);
}
