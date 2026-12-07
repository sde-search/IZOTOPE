using Izotope.Core.Constants;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Вместимость трюма корабля по веществам корпуса.
/// Предел не является массой: кванты здесь не создаются и не исчезают.
/// </summary>
public static class CargoHoldMath
{
    public static UInt128 Capacity(SlotNode ship, MaterialTraitRegistry traits)
    {
        if (ship.Children == null || !ship.Children.TryGetValue("hull", out var hull))
            return UInt128.Zero;

        var materials = BlueprintValidator.FlattenTotalMaterials(hull);
        UInt128 mass = UInt128.Zero;
        UInt128 weightedDensity = UInt128.Zero;
        UInt128 weightedDecay = UInt128.Zero;

        foreach (var (ledger, qty) in materials)
        {
            if (qty == UInt128.Zero)
                continue;
            var trait = traits.GetTraits(ledger);
            mass += qty;
            weightedDensity += qty * (ulong)Math.Max(0L, trait.Density);
            weightedDecay += qty * (ulong)Math.Max(0L, trait.DecayPower);
        }

        if (mass == UInt128.Zero)
            return UInt128.Zero;

        var density = weightedDensity / mass;
        var decay = weightedDecay / mass;
        if (density >= 1000 || decay >= 1000)
            return UInt128.Zero;

        var open = (1000 - density) * (1000 - decay) / 1000;
        return mass * open / 1000;
    }
}
