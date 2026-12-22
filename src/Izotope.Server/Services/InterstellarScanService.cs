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
        string? UnavailableReason)
    {
        public bool Available => UnavailableReason == null;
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
        string ResourceSource);

    public async Task<Profile> GetProfileAsync(long entityId, CancellationToken ct = default)
    {
        var entity = _world != null ? await _world.GetEntityWithSlotsAsync(entityId, ct) : null;
        var catalog = _properties?.Catalog() ?? new Dictionary<string, GameProperty>(StringComparer.Ordinal);
        var attached = entity == null ? [] : OwnedEntityRules.Attached(entity, catalog);
        var scan = FindProperty(attached, "scan");
        var regular = _scannerFuel != null
            ? (await _scannerFuel.GetQuoteAsync(entityId, ct)).PulseCost
            : FuelMath.PulseCost(FuelSettings.Default);

        if (scan == null)
        {
            var defaults = InterstellarScanSettings.From(null, UInt128.One);
            return new Profile(
                false, UInt128.Zero, defaults, regular,
                InterstellarScanMath.ComputePulseCost(defaults, regular),
                "no_interstellar_scanner");
        }

        var usefulMass = entity == null
            ? UInt128.Zero
            : MechanicContextBuilder.Build(entity, scan, catalog).Channel.UsefulMass;
        var settings = InterstellarScanSettings.From(scan.Parameters, usefulMass);
        var cost = InterstellarScanMath.ComputePulseCost(settings, regular);
        return new Profile(
            true,
            usefulMass,
            settings,
            regular,
            cost,
            usefulMass == UInt128.Zero ? "no_useful_mass" : null);
    }

    public async Task<FuelRoute> ResolveFuelRouteAsync(
        long targetEntityId,
        long playerShipId,
        CancellationToken ct = default)
    {
        var targetProps = await LoadAttachedAsync(targetEntityId, ct);
        if (FindProperty(targetProps, "cargo") != null)
            return new FuelRoute(targetEntityId, "cargo");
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
            route.ResourceSource);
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
}
