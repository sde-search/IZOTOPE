using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Services;

namespace Izotope.Server.Realtime;

/// <summary>
/// Дополнительные блоки карточки /api/radar/contact для своей цели:
/// навигация, топливо и трюм. Логика совпадает с PolarRadarEndpoint/FuelEndpoint/CargoEndpoint.
/// </summary>
internal static class RadarContactOwnBlocksBuilder
{
    public static async Task<(
        RadarContactNavigationDto Navigation,
        RadarContactFuelDto? Fuel,
        RadarContactCargoDto? Cargo,
        string? MountedOnEntityId,
        string? MountedOnName,
        IReadOnlyList<RadarContactMountedModuleDto>? MountedModules)> BuildAsync(
        WorldEntityRecord target,
        NavigationRepository navRepo,
        GlyphCodec codec,
        ShipStatsProvider? shipStats,
        ShipFuelProfile? fuelProfile,
        ILedgerService? ledger,
        PropertyFileStore? propertyStore,
        AntennaRepository? antennaRepo,
        CancellationToken ct,
        WorldRepository? world = null)
    {
        var status = await navRepo.GetFullStatusAsync(target.Id, ct);
        var x = status?.X ?? target.X;
        var y = status?.Y ?? target.Y;
        var mode = status?.Mode ?? "idle";
        var inTransit = mode != "idle";
        var stats = shipStats != null
            ? await shipStats.GetShipStatsAsync(target.Id, ct)
            : null;
        var maxSpeed = stats?.MaxSpeed ?? 0;
        var targetGlyph = status != null && status.Mode == "target"
            ? codec.EncodeStable(status.TargetX, status.TargetY)
            : null;
        var remaining = RemainingDistance(status, x, y, maxSpeed);
        var remainingSeconds = RemainingSeconds(status, x, y, maxSpeed);
        var isDrifting = inTransit
            && maxSpeed > 0
            && FuelTankFill.TryReadState(target.State, out var fill, out _)
            && fill == UInt128.Zero;

        var navigation = new RadarContactNavigationDto
        {
            InTransit = inTransit,
            CourseMode = mode,
            TargetGlyph = targetGlyph,
            HeadingDeg = ResolveHeadingDeg(status, x, y),
            Speed = inTransit ? maxSpeed : 0,
            MaxSpeed = maxSpeed,
            SpeedUnit = "ед./ч",
            RemainingDistance = remaining.ToString(CultureInfo.InvariantCulture),
            EstimatedArrivalUtc = remainingSeconds > 0
                ? DateTimeOffset.UtcNow.AddSeconds(remainingSeconds)
                : null,
            IsDrifting = isDrifting,
        };

        var isModule = string.Equals(target.TemplateName, EntityTemplates.ShipModule, StringComparison.Ordinal);
        var attached = propertyStore != null
            ? OwnedEntityRules.Attached(target, propertyStore.Catalog())
            : [];
        var hasFuelProperty = attached.Any(property =>
            PropertyRules.NormalizeKey(property.Reader) is "fuel" or "tank");
        var hasCargoProperty = attached.Any(property =>
            string.Equals(PropertyRules.NormalizeKey(property.Reader), "cargo", StringComparison.Ordinal));
        var fuel = stats != null && fuelProfile != null && ledger != null
            && (!isModule || hasFuelProperty)
            ? await BuildFuelAsync(target, inTransit, x, y, stats, fuelProfile, ledger, antennaRepo, world, ct)
            : null;
        var cargo = stats != null && ledger != null && propertyStore != null
            && (!isModule || hasCargoProperty)
            ? await BuildCargoAsync(target, stats, ledger, propertyStore, ct)
            : null;
        var mounted = await BuildMountedAsync(target, world, propertyStore, ct);
        return (navigation, fuel, cargo, mounted.OnEntityId, mounted.OnName, mounted.Modules);
    }

    private static async Task<(
        string? OnEntityId,
        string? OnName,
        IReadOnlyList<RadarContactMountedModuleDto>? Modules)> BuildMountedAsync(
        WorldEntityRecord target,
        WorldRepository? world,
        PropertyFileStore? propertyStore,
        CancellationToken ct)
    {
        if (world == null)
            return (null, null, null);
        if (string.Equals(target.TemplateName, EntityTemplates.ShipModule, StringComparison.Ordinal))
        {
            if (target.ParentEntityId is not { } parentId || parentId <= 0)
                return (null, null, null);
            var parent = await world.GetEntityWithSlotsAsync(parentId, ct);
            return (
                parentId.ToString(CultureInfo.InvariantCulture),
                parent == null ? null : NameOf(parent),
                null);
        }

        if (!EntityTemplates.HasCapability(target.TemplateName, EntityCapabilities.CanMove))
            return (null, null, null);
        var mounted = await world.GetMountedModulesAsync(target.Id, ct);
        var catalog = propertyStore?.Catalog() ?? new Dictionary<string, GameProperty>(StringComparer.Ordinal);
        var modules = mounted.Select(module => new RadarContactMountedModuleDto
        {
            Id = module.Id.ToString(CultureInfo.InvariantCulture),
            Name = NameOf(module),
            BlueprintId = module.BlueprintId,
            Mass = ModuleMass.Of(module).ToString(CultureInfo.InvariantCulture),
            Mechanics = MechanicsOf(module, catalog),
        }).ToList();
        return (null, null, modules);
    }

    private static IReadOnlyList<string> MechanicsOf(
        WorldEntityRecord entity,
        IReadOnlyDictionary<string, GameProperty> catalog)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in entity.Properties)
        {
            if (!catalog.TryGetValue(id, out var property))
                continue;
            var key = PropertyRules.NormalizeKey(property.Reader);
            if (key.Length > 0 && seen.Add(key))
                result.Add(key);
        }
        return result;
    }

    private static string NameOf(WorldEntityRecord entity) =>
        string.IsNullOrWhiteSpace(entity.DisplayName)
            ? entity.Id.ToString(CultureInfo.InvariantCulture)
            : entity.DisplayName.Trim();

    private static async Task<RadarContactFuelDto> BuildFuelAsync(
        WorldEntityRecord target,
        bool inTransit,
        long x,
        long y,
        EntityComputedStats stats,
        ShipFuelProfile fuelProfile,
        ILedgerService ledger,
        AntennaRepository? antennaRepo,
        WorldRepository? world,
        CancellationToken ct)
    {
        var shipEid = new EntityId((ulong)target.Id);
        var protAcc = AccountId.From(shipEid, SubstanceLedgers.Protium);
        var slagAcc = AccountId.From(shipEid, SubstanceLedgers.Slag);
        var posted = await ledger.GetPostedBatchAsync([protAcc, slagAcc]);
        var protium = posted.TryGetValue(protAcc, out var p) ? p.Balance : UInt128.Zero;
        var slag = posted.TryGetValue(slagAcc, out var s) ? s.Balance : UInt128.Zero;

        var antennaMode = antennaRepo != null
            ? (await antennaRepo.GetAsync(target.Id, ct)).Mode
            : "silence";
        var tankCap = stats.TankCapacity;
        var installedProtium = InstalledProtium(target);
        var fill = FuelTankFill.Resolve(target.State, protium, installedProtium, tankCap);
        var cargoProtium = FuelTankFill.CargoProtium(protium, fill);
        var profile = await fuelProfile.GetAsync(target.Id, ct);
        var settings = profile.Settings;
        var burnPerHour = inTransit
            ? FuelMath.ComputeFlightBurn(
                settings,
                antennaMode,
                profile.Modifiers,
                profile.Mass,
                profile.TotalMass,
                profile.CargoMass).FuelToBurn
            : UInt128.Zero;
        var harvestPerHour = UInt128.Zero;
        if (!inTransit && world != null)
        {
            var nearest = await world.FindNearestStarAsync(x, y, ct);
            if (nearest.HasValue
                && (settings.HarvestRadius <= 0
                    || FuelMath.WithinHarvestRadius(settings, nearest.Value.DistanceSquared)))
            {
                var distanceSq = new UInt128(0, (ulong)Math.Max(0L, nearest.Value.DistanceSquared));
                harvestPerHour = FuelMath.ComputeIdleHarvest(
                    settings, fill, tankCap, antennaMode, distanceSq);
            }
        }

        return new RadarContactFuelDto
        {
            Protium = fill.ToString(CultureInfo.InvariantCulture),
            TankCapacity = tankCap.ToString(CultureInfo.InvariantCulture),
            CargoProtium = cargoProtium.ToString(CultureInfo.InvariantCulture),
            Slag = slag.ToString(CultureInfo.InvariantCulture),
            BurnPerHour = burnPerHour.ToString(CultureInfo.InvariantCulture),
            HarvestPerHour = harvestPerHour.ToString(CultureInfo.InvariantCulture),
            InTransit = inTransit,
        };
    }

    private static async Task<RadarContactCargoDto> BuildCargoAsync(
        WorldEntityRecord target,
        EntityComputedStats stats,
        ILedgerService ledger,
        PropertyFileStore propertyStore,
        CancellationToken ct)
    {
        var node = BlueprintSerializer.Deserialize(target.SlotsJson);
        var installed = node == null
            ? new Dictionary<LedgerId, UInt128>()
            : BlueprintValidator.FlattenTotalMaterials(node);
        var hullCapacity = node == null
            ? UInt128.Zero
            : CargoHoldMath.Capacity(node, MaterialTraitRegistry.Default);
        var catalog = propertyStore.Catalog();
        var attached = target.Properties
            .Select(id => catalog.GetValueOrDefault(id))
            .Where(property => property != null)
            .Select(property => property!)
            .ToList();
        var capacity = CargoCapacity.Resolve(
            attached,
            hullCapacity,
            Izotope.Core.Mechanics.Randomizer.Default,
            (ulong)target.Id).Capacity;

        var balances = new Dictionary<LedgerId, UInt128>();
        var ship = new EntityId((ulong)target.Id);
        var accounts = SubstanceLedgers.AllSubstances
            .Select(id => AccountId.From(ship, id))
            .ToList();
        var posted = await ledger.GetBalancesAsync(accounts);
        foreach (var id in SubstanceLedgers.AllSubstances)
        {
            if (posted.TryGetValue(AccountId.From(ship, id), out var mass) && mass.Value > UInt128.Zero)
                balances[id] = mass.Value;
        }

        var fuel = FuelTankFill.Reserve(target.State, balances, installed, stats.TankCapacity);
        var stacks = CargoBook.Stacks(balances, installed, fuel);
        var used = CargoBook.Used(stacks);

        return new RadarContactCargoDto
        {
            Used = used.ToString(CultureInfo.InvariantCulture),
            Capacity = capacity.ToString(CultureInfo.InvariantCulture),
            OverCapacity = used > capacity,
            Items = stacks.Select(stack => new RadarContactCargoItemDto
            {
                LedgerId = stack.Ledger.Value.ToString(CultureInfo.InvariantCulture),
                Name = SubstanceNames.GetName(stack.Ledger),
                Tier = SubstanceNames.TierOf(stack.Ledger),
                Amount = stack.Amount.ToString(CultureInfo.InvariantCulture),
            }).ToList(),
        };
    }

    private static UInt128 InstalledProtium(WorldEntityRecord entity)
    {
        var node = BlueprintSerializer.Deserialize(entity.SlotsJson);
        if (node == null)
            return UInt128.Zero;
        var materials = BlueprintValidator.FlattenTotalMaterials(node);
        return materials.GetValueOrDefault(SubstanceLedgers.Protium);
    }

    private static UInt128 RemainingDistance(
        ActiveCourseRecord? status,
        long x,
        long y,
        long speed)
    {
        if (status == null || status.Mode == "idle")
            return UInt128.Zero;
        if (status.Mode == "target")
            return IntegerMath.Sqrt(WaveGeometry.DistSq(x, y, status.TargetX, status.TargetY));
        return new UInt128(0, (ulong)Math.Max(0L, status.RemainingHours ?? 0))
            * (ulong)Math.Max(0L, speed);
    }

    private static int? ResolveHeadingDeg(ActiveCourseRecord? status, long x, long y)
    {
        if (status == null || status.Mode == "idle")
            return null;
        if (status.Mode == "heading")
            return status.HeadingDeg is { } heading ? ((heading % 360) + 360) % 360 : null;
        if (status.Mode != "target")
            return null;

        var (bearing, _) = PolarProjection.Compute(x, y, status.TargetX, status.TargetY);
        var rounded = (int)Math.Round(bearing, MidpointRounding.AwayFromZero);
        return ((rounded % 360) + 360) % 360;
    }

    private static long RemainingSeconds(
        ActiveCourseRecord? status,
        long x,
        long y,
        long speed)
    {
        if (status == null || status.Mode == "idle")
            return 0;
        if (status.Mode == "heading")
        {
            if (status.RemainingSeconds.HasValue)
                return Math.Max(0L, status.RemainingSeconds.Value);
            return Math.Max(0L, (status.RemainingHours ?? 0) * 3600L);
        }
        if (status.Mode == "target")
        {
            if (speed <= 0)
                return 0;
            var distance = RemainingDistance(status, x, y, speed);
            var scaled = distance * (UInt128)3600 + ((UInt128)(ulong)speed - 1);
            var seconds = scaled / (UInt128)(ulong)speed;
            return seconds > (UInt128)long.MaxValue ? long.MaxValue : (long)seconds;
        }

        return 0;
    }
}
