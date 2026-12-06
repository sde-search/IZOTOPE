using Izotope.Core.Simulation;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Вычисляет ёмкость топливного бака (TankCapacity) по массе и экранированию слота "tank".
/// Базовый бак (500 000 Bullder) даёт ~10 000 квантов Protium.
/// </summary>
public sealed class TankCapacityContributor : IEntityStatContributor
{
    public void Apply(SlotNode root, MaterialTraitRegistry traits, EntityComputedStatsBuilder stats)
    {
        if (!root.Children.TryGetValue("tank", out var tankNode))
            return;

        UInt128 capacity = UInt128.Zero;
        foreach (var fill in tankNode.Materials.Values)
        {
            var t = traits.GetTraits(fill.LedgerId);
            // Каждые 50 квантов стенки бака + бонус от Shielding дают кванты объёма бака
            var bonusPermille = (ulong)(800 + (t.Shielding / 2)); // ~1000‰ для Bullder
            capacity += (fill.Mass * bonusPermille) / 50_000;
        }

        if (capacity > UInt128.Zero)
            stats.TankCapacity = capacity;
        else
            stats.TankCapacity = new UInt128(0, FuelPhysics.DefaultTankCapacity);
    }
}
