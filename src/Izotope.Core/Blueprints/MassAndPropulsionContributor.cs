namespace Izotope.Core.Blueprints;

/// <summary>
/// Легаси. Скорость полёта задаёт свойство с ключом speed. Этот расчёт — запасной путь.
/// Вычисляет общую массу сущности (по всем вложенным слотам), итоговую скорость MaxSpeed,
/// защиту корпуса ShieldRating и рейтинг жизнеобеспечения BioSupportRating.
/// </summary>
public sealed class MassAndPropulsionContributor : IEntityStatContributor
{
    private const long BaseSpeed = 42;

    public void Apply(SlotNode root, MaterialTraitRegistry traits, EntityComputedStatsBuilder stats)
    {
        var allMaterials = BlueprintValidator.FlattenTotalMaterials(root);
        UInt128 totalMass = UInt128.Zero;
        UInt128 weightedDensity = UInt128.Zero;
        UInt128 weightedShield = UInt128.Zero;
        UInt128 weightedBio = UInt128.Zero;

        foreach (var (ledger, mass) in allMaterials)
        {
            var t = traits.GetTraits(ledger);
            totalMass += mass;
            weightedDensity += mass * (ulong)t.Density;
            weightedShield += mass * (ulong)t.Shielding;
            weightedBio += mass * (ulong)t.BioCompatibility;
        }

        stats.TotalMass = totalMass;
        if (totalMass == UInt128.Zero)
            return;

        stats.ShieldRating = (long)(weightedShield / totalMass);
        stats.BioSupportRating = (long)(weightedBio / totalMass);

        // Тяга двигателя из слота "engine": зависит от массы камеры и EnergyOutput её материала
        if (!root.Children.TryGetValue("engine", out var engineNode))
            return;

        UInt128 thrust = UInt128.Zero;
        foreach (var fill in engineNode.Materials.Values)
        {
            var t = traits.GetTraits(fill.LedgerId);
            thrust += fill.Mass * (ulong)(200 + t.EnergyOutput);
        }

        if (thrust == UInt128.Zero)
            return;

        // Эффективная инерционная масса зависит от средней плотности конструкции
        var avgDensity = (long)(weightedDensity / totalMass);
        var inertia = (totalMass * (ulong)(500 + avgDensity)) / 1_000;
        if (inertia == UInt128.Zero)
            return;

        // Базовая калибровка: стартовый корабль (5M масса, 500k Bullder в двигателе) даёт ~42 ед/ч.
        // Более мощный двигатель (Supercond / RadCore) повышает скорость; тяжёлая броня снижает.
        var speed = (long)((thrust * 145) / (inertia * 100));
        stats.MaxSpeed = Math.Clamp(speed, 10L, 420L);
    }
}
