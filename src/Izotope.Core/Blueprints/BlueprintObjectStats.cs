using Izotope.Core.Simulation;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Легаси. Числа из осей не являются законом. Канал свойства считается отдельно.
/// ТТХ объекта, собранного по чертежу, у которого ещё нет собственной массы.
/// Профиль чертежа — сумма векторов веществ в слотах.
/// </summary>
public static class BlueprintObjectStats
{
    public const long ReferenceDensity = 500;
    public const long ReferenceEnergy = 100;

    public static EntityComputedStats ForObject(EntityComputedStats massStats, BlueprintTraitSum profile)
    {
        if (massStats.TotalMass > UInt128.Zero || profile.SlotCount <= 0)
            return massStats;
        return FromTraitSum(profile);
    }

    public static EntityComputedStats FromTraitSum(BlueprintTraitSum sum)
    {
        if (sum.SlotCount <= 0)
            return new EntityComputedStatsBuilder().Build();

        var slots = (long)sum.SlotCount;
        var density = sum.Density / slots;
        var energy = sum.EnergyOutput / slots;
        var shield = sum.Shielding / slots;
        var bio = sum.BioCompatibility / slots;
        var thermal = sum.ThermalResistance / slots;

        var speed = (42L * Math.Max(1L, energy) * ReferenceDensity) / (Math.Max(1L, density) * ReferenceEnergy);
        var shieldRating = shield + (sum.LinkCount * 5L);
        var saving = (thermal * 150L) / 1_000L;
        var tank = FuelPhysics.DefaultTankCapacity + (ulong)Math.Max(0L, shield) * 20UL;

        return new EntityComputedStatsBuilder
        {
            MaxSpeed = Math.Clamp(speed, 10L, 420L),
            ShieldRating = Math.Clamp(shieldRating, 0L, 1_000L),
            BioSupportRating = Math.Clamp(bio, 0L, 1_000L),
            FuelDeltaPermille = -Math.Clamp(saving, 0L, 150L),
            TankCapacity = new UInt128(0, tank),
        }.Build();
    }
}
