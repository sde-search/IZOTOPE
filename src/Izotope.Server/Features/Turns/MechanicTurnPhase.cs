using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Mechanics;
using Izotope.Infrastructure.Postgres;
using Izotope.Infrastructure.TigerBeetle;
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
    private readonly TigerBeetleLedgerService? _ledger;
    private readonly PropertyFileStore? _properties;
    private readonly IWorldView? _worldView;
    private readonly MechanicRegistry _registry;
    private readonly EffectExecutor _effects;

    public MechanicTurnPhase(
        MechanicRegistry registry,
        EffectExecutor effects,
        IMechanicEntityStore? store = null,
        WorldRepository? world = null,
        WorldEventRepository? events = null,
        PlayerRepository? players = null,
        TigerBeetleLedgerService? ledger = null,
        PropertyFileStore? properties = null,
        IWorldView? worldView = null)
    {
        _registry = registry;
        _effects = effects;
        _store = store;
        _world = world;
        _events = events;
        _players = players;
        _ledger = ledger;
        _properties = properties;
        _worldView = worldView;
    }

    public int Order => 400;

    public async Task ExecuteAsync(TurnTickContext context, CancellationToken ct = default)
    {
        if (_store == null || _properties == null)
            return;

        var entities = await _store.GetEntitiesWithPropertiesAsync(ct);
        var catalog = _properties.Catalog();
        var view = _worldView ?? (_world != null ? new WorldView(_world) : null);

        foreach (var entity in entities)
        {
            var properties = entity.Properties
                .Select(id => catalog.GetValueOrDefault(id))
                .Where(property => property != null)
                .Select(property => property!)
                .ToList();
            if (properties.Count == 0)
                continue;

            var materials = ReadMaterials(entity.SlotsJson);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in properties)
            {
                if (!seen.Add(PropertyRules.NormalizeKey(property.Reader)))
                    continue;
                var mechanic = _registry.Find(property.Reader);
                if (mechanic is not ITurnMechanic turnMechanic)
                    continue;

                var state = ReadState(entity.State, property.Reader);
                var entityId = new EntityId((ulong)entity.Id);
                var effects = new List<MechanicEffect>();
                if (mechanic is IStatefulMechanic stateful && state == "{}")
                {
                    state = stateful.CreateInitialState(new MechanicContext
                    {
                        Cells = materials,
                        TotalMass = SumMass(materials),
                        Properties = [property],
                        Parameters = property.Parameters,
                        Traits = MaterialTraitRegistry.Default,
                    });
                    effects.Add(new SetStateEffect(entityId, property.Reader, state));
                }

                var runtime = new MechanicRuntimeContext
                {
                    Context = new MechanicContext
                    {
                        Cells = materials,
                        TotalMass = SumMass(materials),
                        Properties = [property],
                        Parameters = property.Parameters,
                        Traits = MaterialTraitRegistry.Default,
                        StateJson = state,
                        Channel = ChannelOf(materials, property),
                    },
                    EntityId = entityId,
                    BlueprintId = entity.BlueprintId,
                    StateJson = state,
                    Turn = context.CurrentTurn,
                    World = view ?? throw new InvalidOperationException("IWorldView не подключён."),
                };

                effects.AddRange(turnMechanic.OnTick(runtime));
                if (effects.Count == 0)
                    continue;

                await _effects.ExecuteAsync(effects, new EffectContext
                {
                    Turn = context.CurrentTurn,
                    World = _world,
                    Events = _events,
                    Players = _players,
                    Ledger = _ledger,
                }, ct);
            }
        }
    }

    private static List<MaterialFill> ReadMaterials(string slotsJson)
    {
        var node = Izotope.Infrastructure.Blueprints.BlueprintSerializer.Deserialize(slotsJson);
        if (node == null)
            return [];
        return BlueprintValidator.FlattenTotalMaterials(node)
            .Select(pair => new MaterialFill(pair.Key, pair.Value))
            .ToList();
    }

    private static UInt128 SumMass(IEnumerable<MaterialFill> materials)
    {
        UInt128 sum = UInt128.Zero;
        foreach (var material in materials)
            sum += material.Mass;
        return sum;
    }

    private static string ReadState(string stateJson, string key)
    {
        try
        {
            using var document = JsonDocument.Parse(stateJson);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty(key, out var value))
                return value.GetRawText();
        }
        catch (JsonException)
        {
            // повреждённое состояние — начинаем с пустого
        }

        return "{}";
    }

    private static PropertyChannel ChannelOf(
        IReadOnlyList<MaterialFill> materials,
        GameProperty property)
    {
        if (property.Substances.Count == 0)
            return PropertyChannel.Empty;

        var substances = property.Substances;
        UInt128 useful = UInt128.Zero;
        UInt128 cells = UInt128.Zero;
        foreach (var material in materials)
        {
            var share = 0;
            foreach (var substance in substances)
                share = Math.Max(share, SubstanceComposition.SharePermille(material.LedgerId, substance));
            if (!SubstanceComposition.PassesThreshold(share))
                continue;
            cells += material.Mass;
            useful += material.Mass * (UInt128)share / (UInt128)SubstanceComposition.ShareScale;
        }

        if (cells == UInt128.Zero)
            return PropertyChannel.Empty;
        return new PropertyChannel(useful, cells, (int)(useful * 1000 / cells));
    }
}
