using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Mechanics;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Realtime;
using Izotope.Server.Services;

namespace Izotope.Server.Features.Turns;

/// <summary>
/// Обходит сущности с properties, вызывает ITurnMechanic.OnTick и применяет эффекты.
/// Новые механики находятся через реестр; фаза о них не знает.
/// </summary>
public sealed class MechanicTurnPhase : IServerTurnPhase
{
    private readonly IMechanicEntityStore? _store;
    private readonly WorldRepository? _world;
    private readonly WorldEventRepository? _events;
    private readonly PlayerRepository? _players;
    private readonly ILedgerService? _ledger;
    private readonly NavigationRepository? _navigation;
    private readonly PropertyFileStore? _properties;
    private readonly IWorldView? _worldView;
    private readonly BlueprintCatalogProvider? _blueprints;
    private readonly MechanicRegistry _registry;
    private readonly EffectExecutor _effects;
    private readonly EntityCommandGate? _commandGate;
    private readonly SimulationOptions? _options;
    private readonly SpatialGrid? _grid;
    private readonly ActiveEntityTracker? _tracker;

    public MechanicTurnPhase(
        MechanicRegistry registry,
        EffectExecutor effects,
        IMechanicEntityStore? store = null,
        WorldRepository? world = null,
        WorldEventRepository? events = null,
        PlayerRepository? players = null,
        ILedgerService? ledger = null,
        PropertyFileStore? properties = null,
        IWorldView? worldView = null,
        BlueprintCatalogProvider? blueprints = null,
        NavigationRepository? navigation = null,
        EntityCommandGate? commandGate = null,
        SimulationOptions? options = null,
        SpatialGrid? grid = null,
        ActiveEntityTracker? tracker = null)
    {
        _registry = registry;
        _effects = effects;
        _store = store;
        _world = world;
        _events = events;
        _players = players;
        _ledger = ledger;
        _navigation = navigation;
        _properties = properties;
        _worldView = worldView;
        _blueprints = blueprints;
        _commandGate = commandGate;
        _options = options;
        _grid = grid;
        _tracker = tracker;
    }

    public int Order => 400;

    public async Task ExecuteAsync(TurnTickContext context, CancellationToken ct = default)
    {
        if (_store == null || _properties == null)
            return;

        var dtSeconds = context.DtSeconds;
        var options = _options;
        var catalog = _properties.Catalog();
        var view = _worldView ?? (_world != null ? new WorldView(_world, _ledger) : null);
        var blueprints = _blueprints == null
            ? EmptyBlueprintView.Instance
            : await _blueprints.LoadAsync(ct);
        var agingInterval = Math.Max(1, options?.AgingIntervalSeconds ?? 60);
        var scheduled = new List<(long Id, ActiveFlags Flags, Izotope.Core.Storage.WorldEntityRecord? Entity)>();
        if (_tracker != null && _world != null)
        {
            var agingIds = new List<long>();
            foreach (var (id, flags) in _tracker.Snapshot())
            {
                if ((flags & ~ActiveFlags.Aging) == 0)
                {
                    if (context.CurrentTurn < agingInterval || context.CurrentTurn % agingInterval != 0)
                        continue;
                    agingIds.Add(id);
                }
                else
                {
                    scheduled.Add((id, flags, null));
                }
            }
            if (agingIds.Count > 0)
            {
                foreach (var entity in await _world.GetEntitiesWithSlotsByIdsAsync(agingIds, ct))
                    scheduled.Add((entity.Id, ActiveFlags.Aging, entity));
            }
        }
        else
        {
            foreach (var raw in await _store.GetEntitiesWithPropertiesAsync(ct))
                scheduled.Add((raw.Id, ActiveFlags.None, raw));
        }

        foreach (var (scheduledId, flags, listed) in scheduled)
        {
            // Один gate на сущность: команда игрока и тик не перезаписывают состояние друг друга.
            using var lease = _commandGate == null
                ? null
                : await _commandGate.AcquireAsync(scheduledId, ct);
            var entity = listed ?? (_world != null
                ? await _world.GetEntityWithSlotsAsync(scheduledId, ct)
                : null);
            if (entity == null)
                continue;

            var properties = entity.Properties
                .Select(id => catalog.GetValueOrDefault(id))
                .Where(property => property != null)
                .Select(property => property!)
                .ToList();
            if (properties.Count == 0)
                continue;

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in properties)
            {
                if (!seen.Add(PropertyRules.NormalizeKey(property.Reader)))
                    continue;
                if (flags != ActiveFlags.None && !FlagAllowsMechanic(flags, property.Reader))
                    continue;

                try
                {
                    var mechanic = _registry.Find(property.Reader);
                    if (mechanic is not ITurnMechanic turnMechanic)
                        continue;

                    var builtContext = MechanicContextBuilder.Build(
                        entity, property, catalog, Randomizer.Default, (ulong)entity.Id);
                    var state = builtContext.StateJson;
                    var entityId = new EntityId((ulong)entity.Id);
                    var effects = new List<MechanicEffect>();
                    if (mechanic is IStatefulMechanic stateful && state == "{}")
                    {
                        state = stateful.CreateInitialState(builtContext);
                        effects.Add(new SetStateEffect(entityId, property.Reader, state));
                    }

                    var runtime = new MechanicRuntimeContext
                    {
                        Context = new MechanicContext
                        {
                            Cells = builtContext.Cells,
                            TotalMass = builtContext.TotalMass,
                            Properties = builtContext.Properties,
                            Parameters = builtContext.Parameters,
                            Traits = builtContext.Traits,
                            Channel = builtContext.Channel,
                            StateJson = state,
                            Randomizer = builtContext.Randomizer,
                            Seed = builtContext.Seed,
                        },
                        EntityId = entityId,
                        BlueprintId = entity.BlueprintId,
                        StateJson = state,
                        Turn = context.CurrentTurn,
                        DtSeconds = dtSeconds,
                        AgingIntervalSeconds = options?.AgingIntervalSeconds ?? 60,
                        World = view ?? throw new InvalidOperationException("IWorldView не подключён."),
                        AllProperties = builtContext.Properties,
                        AllCells = builtContext.Cells,
                        SpeedLawKeys = _registry.All
                            .Where(mechanic => mechanic is ISpeedLaw)
                            .Select(mechanic => mechanic.Key)
                            .ToList(),
                        Blueprints = blueprints,
                        Randomizer = Randomizer.Default,
                        Seed = (ulong)entity.Id,
                    };

                    var mechanicEffects = mechanic is IAsyncTurnMechanic asyncTurn
                        ? await asyncTurn.OnTickAsync(runtime, ct)
                        : turnMechanic.OnTick(runtime);
                    effects.AddRange(mechanicEffects);
                    if (effects.Count == 0)
                        continue;

                    var effectContext = new EffectContext
                    {
                        Turn = context.CurrentTurn,
                        World = _world,
                        Events = _events,
                        Players = _players,
                        Ledger = _ledger,
                        Navigation = _navigation,
                    };
                    await _effects.ExecuteAsync(effects, effectContext, ct);
                    UpdateGrid(effects, effectContext);
                    if (context.Realtime != null)
                    {
                        context.Realtime.Enqueue(
                            RealtimeStreams.Entity(entity.Id),
                            context.CurrentTurn,
                            RealtimeEventTypes.MechanicUpdated,
                            new MechanicUpdatedPayload
                            {
                                EntityId = entity.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                                MechanicKey = property.Reader,
                                Turn = context.CurrentTurn,
                                AppliedEffects = effects.Count,
                                Status = "tick",
                            });
                        EnqueueLifecycle(context, effects, effectContext);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    if (_events == null)
                        continue;

                    try
                    {
                        await _events.AppendAsync(
                            context.CurrentTurn,
                            "mechanic_error",
                            $"Механика '{property.Reader}' на сущности {entity.Id}: {ex.Message}",
                            entity.Id,
                            ct);
                    }
                    catch
                    {
                        // Ошибка записи события не должна ронять фазу целиком.
                    }
                }
            }
        }
    }

    private static bool FlagAllowsMechanic(ActiveFlags flags, string? reader)
    {
        var key = PropertyRules.NormalizeKey(reader);
        if (key == "aging") return flags.HasFlag(ActiveFlags.Aging);
        if (key.StartsWith("mining.", StringComparison.Ordinal)) return flags.HasFlag(ActiveFlags.Mining);
        if (key.StartsWith("craft.", StringComparison.Ordinal)) return flags.HasFlag(ActiveFlags.Craft);
        if (key == "construction") return flags.HasFlag(ActiveFlags.Construction);
        if (key == "ai") return flags.HasFlag(ActiveFlags.Ai);
        if (key == "disintegration") return flags.HasFlag(ActiveFlags.Disintegration);
        return true;
    }

    private void UpdateGrid(
        IReadOnlyList<MechanicEffect> effects,
        EffectContext effectContext)
    {
        if (_grid == null)
            return;
        foreach (var effect in effects)
        {
            if (effect is BuildEntityEffect build
                && effectContext.CreatedEntities.TryGetValue(effect, out var createdId))
                _grid.Upsert(createdId, build.X, build.Y, build.Category);
            else if (effect is DeleteEntityEffect deleted)
                _grid.Remove(checked((long)deleted.Entity.Value));
        }
    }

    private static void EnqueueLifecycle(
        TurnTickContext context,
        IReadOnlyList<MechanicEffect> effects,
        EffectContext effectContext)
    {
        if (context.Realtime == null)
            return;
        foreach (var effect in effects)
        {
            if (effect is BuildEntityEffect build
                && effectContext.CreatedEntities.TryGetValue(effect, out var createdId))
            {
                context.Realtime.Enqueue(
                    RealtimeStreams.Entity(createdId),
                    context.CurrentTurn,
                    RealtimeEventTypes.EntityLifecycle,
                    new LifecyclePayload
                    {
                        EntityId = createdId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        Action = "created",
                        Turn = context.CurrentTurn,
                        BlueprintId = build.BlueprintId,
                        Category = build.Category,
                        DisplayName = build.DisplayName,
                        ParentEntityId = build.Parent?.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        ControllerPlayerId = build.ControllerPlayerId?.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    });
            }
            else if (effect is DeleteEntityEffect deleted)
            {
                context.Realtime.Enqueue(
                    RealtimeStreams.Entity(checked((long)deleted.Entity.Value)),
                    context.CurrentTurn,
                    RealtimeEventTypes.EntityLifecycle,
                    new LifecyclePayload
                    {
                        EntityId = deleted.Entity.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        Action = "deleted",
                        Turn = context.CurrentTurn,
                    });
            }
        }
    }
}
