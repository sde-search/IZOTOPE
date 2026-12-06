namespace Izotope.Core.Blueprints;

/// <summary>
/// Вычисляет модификатор расхода топлива (FuelDeltaPermille) от термоизоляции в слоте "engine".
/// Например, добавление AeroGel (высокий ThermalResistance) снижает расход топлива до -15% (-150‰).
/// </summary>
public sealed class FuelEfficiencyContributor : IEntityStatContributor
{
    public void Apply(SlotNode root, MaterialTraitRegistry traits, EntityComputedStatsBuilder stats)
    {
        if (!root.Children.TryGetValue("engine", out var engineNode))
            return;

        if (!engineNode.Materials.TryGetValue("insulation", out var ins) || ins.Mass == UInt128.Zero)
            return;

        var t = traits.GetTraits(ins.LedgerId);
        // Максимум экономии до -150‰ (-15%) при высоком ThermalResistance
        var saving = Math.Clamp((t.ThermalResistance * 150) / 1_000, 0L, 150L);
        stats.FuelDeltaPermille -= saving;
    }
}
