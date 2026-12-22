using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Services;

/// <summary>
/// Профиль межзвёздного сканера по свойству scan, выбор плательщика топлива
/// (свой трюм или трюм флагмана для стационарного модуля) и цена импульса ×2.
/// </summary>
public sealed class InterstellarScanService
{
    private readonly WorldRepository? _world;
    private readonly PropertyFileStore? _properties;
    private readonly ScannerCargoFuelService? _scannerFuel;
    private readonly ShipStatsProvider? _shipStats;

    public InterstellarScanService(
        WorldRepository? world = null,
        PropertyFileStore? properties = null,
        ShipStatsProvider? shipStats = null,
        ScannerCargoFuelService? scannerFuel = null)
    {
        _world = world;
        _properties = properties;
        _shipStats = shipStats;
        _scannerFuel = scannerFuel;
    }

    public sealed record Profile(
        bool HasProperty,
        UInt128 UsefulMass,
        InterstellarScanSettings Settings,
        UInt128 RegularPulseCost,
        UInt128 InterstellarPulseCost,
        string? UnavailableReason,
        IReadOnlyList<string>? MountedModules = null)
    {
        public bool Available => UnavailableReason == null;
        public IReadOnlyList<string> MountedModuleNames => MountedModules ?? [];
    }

    public sealed record FuelRoute(long PayerEntityId, string ResourceSource);

    public sealed record ScannerInfo(
        bool Available,
        string? Reason,
        bool RequiresIdle,
        long BaseRange360,
        long MaxBeamRange,
        long WaveSpeedUnitsPerSec,
        int PulseCostMultiplier,
        UInt128 PulseCost,
        UInt128 AvailableProtium,
        string ResourceSource)
    {
        public IReadOnlyList<string> MountedModuleNames { get; init; } = [];
    }

    public async Task<Profile> GetProfileAsync(long entityId, CancellationToken ct = default)
    {
        var entity = _world != null ? await _world.GetEntityWithSlotsAsync(entityId, ct) : null;
        var catalog = _properties?.Catalog() ?? new Dictionary<string, GameProperty>(StringComparer.Ordinal);
        var attached = entity == null ? [] : OwnedEntityRules.Attached(entity, catalog);
        var scan = FindProperty(attached, "scan");
        var regular = _scannerFuel != null
            ? (await _scannerFuel.GetQuoteAsync(entityId, ct)).PulseCost
            : FuelMath.PulseCost(FuelSettings.Default);

        var mounted = entity != null && _world != null
            ? await _world.GetMountedModulesAsync(entityId, ct)
            : [];
        var sources = new List<(WorldEntityRecord Entity, GameProperty Property)>();
        if (entity != null && scan != null)
            sources.Add((entity, scan));
        var mountedNames = new List<string>();
        foreach (var module in mounted)
        {
            var moduleScan = FindProperty(OwnedEntityRules.Attached(module, catalog), "scan");
            if (moduleScan == null)
                continue;
            sources.Add((module, moduleScan));
            mountedNames.Add(ModuleName(module));
        }

        if (sources.Count == 0)
        {
            var defaults = InterstellarScanSettings.From(null, UInt128.One);
            return new Profile(
                false, UInt128.Zero, defaults, regular,
                InterstellarScanMath.ComputePulseCost(defaults, regular),
                "no_interstellar_scanner",
                mountedNames);
        }

        var usefulMass = UInt128.Zero;
        foreach (var (sourceEntity, sourceProperty) in sources)
        {
            var mass = MechanicContextBuilder.Build(sourceEntity, sourceProperty, catalog).Channel.UsefulMass;
            usefulMass = usefulMass > UInt128.MaxValue - mass ? UInt128.MaxValue : usefulMass + mass;
        }

        var primary = scan ?? sources[0].Property;
        var settings = InterstellarScanSettings.From(primary.Parameters, usefulMass);
        var cost = InterstellarScanMath.ComputePulseCost(settings, regular);
        return new Profile(
            true,
            usefulMass,
            settings,
            regular,
            cost,
            usefulMass == UInt128.Zero ? "no_useful_mass" : null,
            mountedNames);
    }

    public async Task<FuelRoute> ResolveFuelRouteAsync(
        long targetEntityId,
        long playerShipId,
        CancellationToken ct = default)
    {
        var targetProps = await LoadAttachedAsync(targetEntityId, ct);
        if (FindProperty(targetProps, "cargo") != null)
            return new FuelRoute(targetEntityId, "cargo");
        if (_world != null)
        {
            var target = await _world.GetEntityWithSlotsAsync(targetEntityId, ct);
            if (target?.ParentEntityId is { } parentId && parentId > 0)
                return new FuelRoute(parentId, "flagship_cargo");
        }
        if (targetEntityId != playerShipId)
            return new FuelRoute(playerShipId, "flagship_cargo");
        return new FuelRoute(targetEntityId, "none");
    }

    public async Task<ScannerInfo> GetScannerInfoAsync(
        long entityId,
        long playerShipId,
        CancellationToken ct = default)
    {
        var profile = await GetProfileAsync(entityId, ct);
        var route = await ResolveFuelRouteAsync(entityId, playerShipId, ct);
        var quote = _scannerFuel != null && route.ResourceSource != "none"
            ? await _scannerFuel.GetQuoteAsync(route.PayerEntityId, ct)
            : null;
        return new ScannerInfo(
            profile.Available,
            profile.UnavailableReason,
            RequiresIdle: true,
            profile.Settings.BaseRange360,
            profile.Settings.MaxBeamRange,
            profile.Settings.WaveSpeedUnitsPerSec,
            profile.Settings.PulseCostMultiplier,
            profile.InterstellarPulseCost,
            quote?.CargoProtium ?? UInt128.Zero,
            route.ResourceSource)
        {
            MountedModuleNames = profile.MountedModuleNames,
        };
    }

    private async Task<IReadOnlyList<GameProperty>> LoadAttachedAsync(long entityId, CancellationToken ct)
    {
        if (_world == null || _properties == null)
            return [];
        var entity = await _world.GetEntityWithSlotsAsync(entityId, ct);
        return entity == null ? [] : OwnedEntityRules.Attached(entity, _properties.Catalog());
    }

    private static GameProperty? FindProperty(IReadOnlyList<GameProperty> properties, string reader) =>
        properties.FirstOrDefault(property => string.Equals(
            PropertyRules.NormalizeKey(property.Reader), reader, StringComparison.Ordinal));

    private static string ModuleName(WorldEntityRecord module) =>
        string.IsNullOrWhiteSpace(module.DisplayName)
            ? (module.BlueprintId ?? $"#{module.Id}")
            : module.DisplayName.Trim();
}
