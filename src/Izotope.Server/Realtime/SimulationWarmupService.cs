using System.Text.Json;
using Izotope.Core.Constants;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Izotope.Server.Realtime;

/// <summary>Однократный прогрев Active Set, SpatialGrid-заготовки и горячих накопителей при старте.</summary>
public sealed class SimulationWarmupService : IHostedService
{
    private readonly ActiveEntityTracker _active;
    private readonly SimulationAccumulatorStore _accumulators;
    private readonly NavigationRepository? _navigation;
    private readonly WorldRepository? _world;
    private readonly SignalWaveRepository? _waves;
    private readonly PropertyFileStore? _properties;
    private readonly ILogger<SimulationWarmupService> _logger;

    public SimulationWarmupService(
        ActiveEntityTracker active,
        SimulationAccumulatorStore accumulators,
        NavigationRepository? navigation = null,
        WorldRepository? world = null,
        SignalWaveRepository? waves = null,
        PropertyFileStore? properties = null,
        ILogger<SimulationWarmupService>? logger = null)
    {
        _active = active;
        _accumulators = accumulators;
        _navigation = navigation;
        _world = world;
        _waves = waves;
        _properties = properties;
        _logger = logger!;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _accumulators.LoadAsync(cancellationToken);
            if (_navigation != null)
            {
                foreach (var course in await _navigation.GetActiveCourseDetailsAsync(cancellationToken))
                    _active.Add(course.ShipId, ActiveFlags.InTransit);
            }

            if (_world != null)
            {
                foreach (var (shipId, _, _) in await _world.GetAllPlayerShipsAsync(cancellationToken))
                    _active.Add(shipId, ActiveFlags.IdleHarvest);

                if (_properties != null)
                {
                    var catalog = _properties.Catalog();
                    var entities = await _world.GetEntitiesWithPropertiesAsync(cancellationToken);
                    foreach (var entity in entities)
                        WarmFlags(entity, catalog);
                }
            }

            if (_waves != null)
            {
                foreach (var wave in await _waves.GetActiveWavesAsync(cancellationToken))
                    _active.Add(wave.SenderShipId, ActiveFlags.HasWave);
            }
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Simulation warmup failed; starting with partial Active Set.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private void WarmFlags(
        Izotope.Core.Storage.WorldEntityRecord entity,
        IReadOnlyDictionary<string, Izotope.Core.Blueprints.GameProperty> catalog)
    {
        var flags = ActiveFlags.None;
        using var doc = TryParse(entity.State);
        var root = doc?.RootElement;
        foreach (var propertyId in entity.Properties)
        {
            if (!catalog.TryGetValue(propertyId, out var property))
                continue;
            var reader = Izotope.Core.Blueprints.PropertyRules.NormalizeKey(property.Reader);
            if (reader == "ai")
                flags |= ActiveFlags.Ai;
            else if (reader == "construction")
            {
                if (HasNonEmptyArray(root, "construction", "orders"))
                    flags |= ActiveFlags.Construction;
            }
            else if (reader.StartsWith("craft.", StringComparison.Ordinal))
            {
                if (root.HasValue && root.Value.TryGetProperty(reader, out var craftState)
                    && craftState.TryGetProperty("order", out var order)
                    && order.ValueKind != JsonValueKind.Null)
                    flags |= ActiveFlags.Craft;
            }
            else if (reader.StartsWith("mining.", StringComparison.Ordinal))
            {
                if (root.HasValue && root.Value.TryGetProperty(reader, out var mining)
                    && mining.ValueKind == JsonValueKind.Object
                    && (!mining.TryGetProperty("enabled", out var enabled)
                        || enabled.ValueKind != JsonValueKind.False))
                    flags |= ActiveFlags.Mining;
            }
            else if (reader == "aging")
                flags |= ActiveFlags.Aging;
            else if (reader == "disintegration")
            {
                if (HasActiveDisintegration(root, reader))
                    flags |= ActiveFlags.Disintegration;
            }
        }

        if (flags != ActiveFlags.None)
            _active.Add(entity.Id, flags);
    }

    private static bool HasActiveDisintegration(JsonElement? root, string reader)
    {
        if (!root.HasValue || root.Value.ValueKind != JsonValueKind.Object
            || !root.Value.TryGetProperty(reader, out var state)
            || state.ValueKind != JsonValueKind.Object
            || !state.TryGetProperty("order", out var order)
            || order.ValueKind != JsonValueKind.Object
            || !order.TryGetProperty("remaining", out var remaining))
            return false;
        if (remaining.ValueKind == JsonValueKind.Number && remaining.TryGetInt64(out var small))
            return small > 0;
        if (remaining.ValueKind == JsonValueKind.String
            && UInt128.TryParse(remaining.GetString(), out var mass))
            return mass > UInt128.Zero;
        return false;
    }

    private static bool HasNonEmptyArray(JsonElement? root, string stateKey, string arrayKey)
    {
        if (!root.HasValue || root.Value.ValueKind != JsonValueKind.Object)
            return false;
        if (!root.Value.TryGetProperty(stateKey, out var state) || state.ValueKind != JsonValueKind.Object)
            return false;
        return state.TryGetProperty(arrayKey, out var arr)
            && arr.ValueKind == JsonValueKind.Array
            && arr.GetArrayLength() > 0;
    }

    private static JsonDocument? TryParse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            return JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
