using System.Globalization;
using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;

namespace Izotope.Server.Services;

/// <summary>Общие целочисленные правила механики «Расщепление»: трюм, бак и радиус источника.</summary>
public static class DisintegrationRules
{
    public const string Key = "disintegration";
    public const long SourceRadius = 5_000;

    public readonly record struct InputView(UInt128 Available, UInt128 Balance, UInt128 Installed);

    public static bool IsShip(string templateName) =>
        string.Equals(templateName, EntityTemplates.PlayerShip, StringComparison.Ordinal)
        || string.Equals(templateName, EntityTemplates.Ship, StringComparison.Ordinal);

    public static IReadOnlyList<GameProperty> Attached(
        WorldEntityRecord entity,
        IReadOnlyDictionary<string, GameProperty>? catalog)
    {
        if (catalog == null || catalog.Count == 0)
            return [];
        var result = new List<GameProperty>();
        foreach (var id in entity.Properties)
        {
            if (catalog.TryGetValue(id, out var property))
                result.Add(property);
        }
        return result;
    }

    public static GameProperty? PropertyWithReader(IReadOnlyList<GameProperty> attached, string key)
    {
        var normalized = PropertyRules.NormalizeKey(key);
        foreach (var property in attached)
        {
            if (string.Equals(PropertyRules.NormalizeKey(property.Reader), normalized, StringComparison.Ordinal))
                return property;
        }
        return null;
    }

    public static bool HasReader(IReadOnlyList<GameProperty> attached, string key) =>
        PropertyWithReader(attached, key) != null;

    public static IReadOnlyDictionary<LedgerId, UInt128> Installed(WorldEntityRecord entity)
    {
        try
        {
            var node = BlueprintSerializer.Deserialize(entity.SlotsJson);
            if (node == null)
                return new Dictionary<LedgerId, UInt128>();
            return BlueprintValidator.FlattenTotalMaterials(node);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException)
        {
            return new Dictionary<LedgerId, UInt128>();
        }
    }

    public static UInt128 Hull(IReadOnlyDictionary<LedgerId, UInt128> installed)
    {
        var total = UInt128.Zero;
        foreach (var mass in installed.Values)
            total += mass;
        return total;
    }

    public static UInt128 TankCapacityOf(
        WorldEntityRecord entity,
        IReadOnlyDictionary<LedgerId, UInt128> installed,
        IReadOnlyDictionary<string, GameProperty>? catalog)
    {
        var attached = Attached(entity, catalog);
        return TankCapacity.Resolve(attached, Hull(installed), Randomizer.Default, (ulong)entity.Id).Capacity;
    }

    public static InputView FreeInput(
        WorldEntityRecord source,
        LedgerId input,
        IReadOnlyDictionary<LedgerId, UInt128> balances,
        IReadOnlyDictionary<string, GameProperty>? catalog)
    {
        var installed = Installed(source);
        var installedMass = installed.GetValueOrDefault(input);
        var balance = balances.GetValueOrDefault(input);
        var free = CargoLedger.Free(balance, installedMass);
        if (input == SubstanceLedgers.Protium && free > UInt128.Zero)
        {
            var capacity = TankCapacityOf(source, installed, catalog);
            var fill = FuelTankFill.Resolve(source.State, balance, installedMass, capacity);
            var cargoProtium = FuelTankFill.CargoProtium(balance, fill);
            if (cargoProtium < free)
                free = cargoProtium;
        }
        return new InputView(free, balance, installedMass);
    }

    public static (UInt128 Balance, UInt128 CargoAvailable) OutputInfo(
        WorldEntityRecord source,
        LedgerId output,
        IReadOnlyDictionary<LedgerId, UInt128> balances,
        IReadOnlyDictionary<string, GameProperty>? catalog)
    {
        var installed = Installed(source);
        var balance = balances.GetValueOrDefault(output);
        var capacity = TankCapacityOf(source, installed, catalog);
        var reserve = FuelTankFill.Reserve(source.State, balances, installed, capacity);
        var stacks = CargoBook.Stacks(balances, installed, reserve);
        var cargo = UInt128.Zero;
        foreach (var stack in stacks)
        {
            if (stack.Ledger == output)
                cargo += stack.Amount;
        }
        return (balance, cargo);
    }

    /// <summary>Фиксирует текущий fill бака в версии 2, чтобы новый выход 101 остался строго в трюме.</summary>
    public static string FrozenTankState(
        WorldEntityRecord source,
        IReadOnlyDictionary<LedgerId, UInt128> balances,
        IReadOnlyDictionary<string, GameProperty>? catalog)
    {
        var installed = Installed(source);
        var capacity = TankCapacityOf(source, installed, catalog);
        var balance = balances.GetValueOrDefault(SubstanceLedgers.Protium);
        var installedProtium = installed.GetValueOrDefault(SubstanceLedgers.Protium);
        var fill = FuelTankFill.Resolve(source.State, balance, installedProtium, capacity);
        return new FuelTankFill(fill).ToJson();
    }

    public static bool WithinSourceRadius(WorldEntityRecord left, WorldEntityRecord right) =>
        ModuleMountMath.IsWithinMountRange(left.X, left.Y, right.X, right.Y, SourceRadius);

    public static UInt128 DistanceSquared(WorldEntityRecord left, WorldEntityRecord right) =>
        WaveGeometry.DistSq(left.X, left.Y, right.X, right.Y);

    public static string DistanceText(WorldEntityRecord left, WorldEntityRecord right) =>
        ModuleMountMath.ComputeDistance(left.X, left.Y, right.X, right.Y)
            .ToString(CultureInfo.InvariantCulture);

    public static bool SameOwner(WorldEntityRecord device, WorldEntityRecord candidate)
    {
        if (device.Id == candidate.Id)
            return true;
        return device.ControllerPlayerId is not long controller
            || candidate.ControllerPlayerId == controller;
    }
}
