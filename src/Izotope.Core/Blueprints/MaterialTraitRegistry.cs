using System.Collections.Concurrent;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Реестр характеристик всех 58 веществ.
/// Для Яруса 0 (8 прекурсоров) заданы базовые оси; для Ярусов 1–3 свойства
/// вычисляются детерминированно из точного состава прекурсоров (RecipeRegistry.GetExactBatch)
/// в целых числах (0..1000) с возможностью точечного переопределения.
/// </summary>
public sealed class MaterialTraitRegistry
{
    private readonly ConcurrentDictionary<LedgerId, MaterialTraits> _traits = new();

    private static readonly Dictionary<LedgerId, MaterialTraits> BasePrecursorTraits = new()
    {
        [SubstanceLedgers.Anchor]   = new(Density: 1000, Conductivity: 150,  ThermalResistance: 350, Shielding: 400,  EnergyOutput: 50,   QuantumFactor: 0,    BioCompatibility: 100,  DecayPower: 50),
        [SubstanceLedgers.Flow]     = new(Density: 200,  Conductivity: 300,  ThermalResistance: 550, Shielding: 150,  EnergyOutput: 300,  QuantumFactor: 50,   BioCompatibility: 600,  DecayPower: 100),
        [SubstanceLedgers.Bond]     = new(Density: 400,  Conductivity: 250,  ThermalResistance: 300, Shielding: 250,  EnergyOutput: 150,  QuantumFactor: 0,    BioCompatibility: 1000, DecayPower: 50),
        [SubstanceLedgers.Boundary] = new(Density: 650,  Conductivity: 100,  ThermalResistance: 900, Shielding: 1000, EnergyOutput: 50,   QuantumFactor: 50,   BioCompatibility: 100,  DecayPower: 0),
        [SubstanceLedgers.Impulse]  = new(Density: 150,  Conductivity: 450,  ThermalResistance: 100, Shielding: 50,   EnergyOutput: 1000, QuantumFactor: 100,  BioCompatibility: 50,   DecayPower: 250),
        [SubstanceLedgers.Decay]    = new(Density: 500,  Conductivity: 200,  ThermalResistance: 50,  Shielding: 50,   EnergyOutput: 450,  QuantumFactor: 150,  BioCompatibility: 0,    DecayPower: 1000),
        [SubstanceLedgers.Signal]   = new(Density: 250,  Conductivity: 1000, ThermalResistance: 350, Shielding: 300,  EnergyOutput: 300,  QuantumFactor: 250,  BioCompatibility: 150,  DecayPower: 100),
        [SubstanceLedgers.Anomaly]  = new(Density: 100,  Conductivity: 650,  ThermalResistance: 400, Shielding: 300,  EnergyOutput: 400,  QuantumFactor: 1000, BioCompatibility: 50,   DecayPower: 350),
    };

    /// <summary>Расчётные характеристики без правок редактора.</summary>
    public static MaterialTraitRegistry Baseline { get; } = new();

    /// <summary>Живой реестр: расчёт плюс правки из файла игры.</summary>
    public static MaterialTraitRegistry Default { get; } = new();

    public MaterialTraitRegistry()
    {
        foreach (var sub in SubstanceLedgers.AllSubstances)
            _traits[sub] = ComputeFromPrecursors(sub);
    }

    public MaterialTraits GetTraits(LedgerId ledgerId) =>
        _traits.TryGetValue(ledgerId, out var t) ? t : default;

    public void Override(LedgerId ledgerId, MaterialTraits traits) =>
        _traits[ledgerId] = traits;

    /// <summary>
    /// Вычисляет характеристики из текущего рецепта (с учётом переопределений RecipeRegistry).
    /// Использует для расчёта хардкодные BasePrecursorTraits (без переопределений из файла).
    /// </summary>
    public static MaterialTraits ComputeFromPrecursorsStatic(LedgerId substance)
    {
        return ComputeFromPrecursorsStatic(substance, null);
    }

    /// <summary>
    /// То же, но с возможностью передать живой реестр, откуда брать характеристики ингредиентов.
    /// Если liveRegistry == null, используются BasePrecursorTraits.
    /// Если liveRegistry != null, для каждого ингредиента сначала проверяется он,
    /// а при отсутствии — BasePrecursorTraits.
    /// </summary>
    public static MaterialTraits ComputeFromPrecursorsStatic(LedgerId substance,
        MaterialTraitRegistry? liveRegistry)
    {
        if (BasePrecursorTraits.TryGetValue(substance, out var direct))
            return direct;

        var (batch, precursors) = RecipeRegistry.GetExactBatch(substance);
        if (batch == UInt128.Zero)
            return default;

        UInt128 dens = 0, cond = 0, therm = 0, shield = 0, energy = 0, quant = 0, bio = 0, decay = 0;

        foreach (var (prec, qty) in precursors)
        {
            MaterialTraits pt;
            if (liveRegistry != null)
            {
                pt = liveRegistry.GetTraits(prec);
                if (pt.Density == 0 && pt.Conductivity == 0 && pt.ThermalResistance == 0 &&
                    pt.Shielding == 0 && pt.EnergyOutput == 0 && pt.QuantumFactor == 0 &&
                    pt.BioCompatibility == 0 && pt.DecayPower == 0)
                {
                    // В живом реестре данных нет — берём из базы
                    if (!BasePrecursorTraits.TryGetValue(prec, out pt)) continue;
                }
            }
            else
            {
                if (!BasePrecursorTraits.TryGetValue(prec, out pt)) continue;
            }
            dens   += qty * (ulong)pt.Density;
            cond   += qty * (ulong)pt.Conductivity;
            therm  += qty * (ulong)pt.ThermalResistance;
            shield += qty * (ulong)pt.Shielding;
            energy += qty * (ulong)pt.EnergyOutput;
            quant  += qty * (ulong)pt.QuantumFactor;
            bio    += qty * (ulong)pt.BioCompatibility;
            decay  += qty * (ulong)pt.DecayPower;
        }

        return new MaterialTraits(
            Density:           (long)(dens / batch),
            Conductivity:      (long)(cond / batch),
            ThermalResistance: (long)(therm / batch),
            Shielding:         (long)(shield / batch),
            EnergyOutput:      (long)(energy / batch),
            QuantumFactor:     (long)(quant / batch),
            BioCompatibility:  (long)(bio / batch),
            DecayPower:        (long)(decay / batch));
    }

    private static MaterialTraits ComputeFromPrecursors(LedgerId substance)
    {
        return ComputeFromPrecursorsStatic(substance);
    }
}
