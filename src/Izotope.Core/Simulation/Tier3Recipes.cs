using Izotope.Core.Constants;

namespace Izotope.Core.Simulation;

/// <summary>
/// Рецепты Яруса 3 (LedgerId 301..322): природные конгломераты из Яруса 2.
/// Сумма входов каждого рецепта = 100.
/// </summary>
public static class Tier3Recipes
{
    public static IReadOnlyList<SynthesisRecipe> All { get; } =
    [
        new(SubstanceLedgers.SolarCore,         [(SubstanceLedgers.Helios, 70), (SubstanceLedgers.RadCore, 20), (SubstanceLedgers.Supercond, 10)], 100),
        new(SubstanceLedgers.CoronaPlasma,      [(SubstanceLedgers.Helios, 80), (SubstanceLedgers.SynthGas, 20)], 100),
        new(SubstanceLedgers.MagnetarCrust,     [(SubstanceLedgers.Helios, 50), (SubstanceLedgers.ArmorPlate, 30), (SubstanceLedgers.QuantumLens, 20)], 100),
        new(SubstanceLedgers.DwarfAsh,          [(SubstanceLedgers.Lithos, 60), (SubstanceLedgers.RadCore, 25), (SubstanceLedgers.Helios, 15)], 100),
        new(SubstanceLedgers.BasaltRegolith,    [(SubstanceLedgers.Lithos, 70), (SubstanceLedgers.Bullder, 20), (SubstanceLedgers.AeroGel, 10)], 100),
        new(SubstanceLedgers.IronVeins,         [(SubstanceLedgers.Lithos, 50), (SubstanceLedgers.Bullder, 40), (SubstanceLedgers.ArmorPlate, 10)], 100),
        new(SubstanceLedgers.SilicateSand,      [(SubstanceLedgers.Lithos, 60), (SubstanceLedgers.Circuit, 30), (SubstanceLedgers.QuantumLens, 10)], 100),
        new(SubstanceLedgers.RadShale,          [(SubstanceLedgers.Lithos, 60), (SubstanceLedgers.RadCore, 30), (SubstanceLedgers.Supercond, 10)], 100),
        new(SubstanceLedgers.FertileSilt,       [(SubstanceLedgers.Substrate, 60), (SubstanceLedgers.BioGel, 25), (SubstanceLedgers.Vita, 15)], 100),
        new(SubstanceLedgers.Permafrost,        [(SubstanceLedgers.Substrate, 50), (SubstanceLedgers.Polymer, 30), (SubstanceLedgers.AeroGel, 20)], 100),
        new(SubstanceLedgers.CloudGas,          [(SubstanceLedgers.SynthGas, 70), (SubstanceLedgers.AeroGel, 30)], 100),
        new(SubstanceLedgers.StormAmmonia,      [(SubstanceLedgers.SynthGas, 50), (SubstanceLedgers.Polymer, 30), (SubstanceLedgers.BioGel, 20)], 100),
        new(SubstanceLedgers.MetallicHydrogen,  [(SubstanceLedgers.HyperFuel, 50), (SubstanceLedgers.Supercond, 30), (SubstanceLedgers.SynthGas, 20)], 100),
        new(SubstanceLedgers.DeepCoreSlurry,    [(SubstanceLedgers.Lithos, 40), (SubstanceLedgers.SynthGas, 40), (SubstanceLedgers.RadCore, 20)], 100),
        new(SubstanceLedgers.Chondrite,         [(SubstanceLedgers.Lithos, 60), (SubstanceLedgers.Bullder, 25), (SubstanceLedgers.Circuit, 15)], 100),
        new(SubstanceLedgers.CometIce,          [(SubstanceLedgers.BioGel, 50), (SubstanceLedgers.Polymer, 30), (SubstanceLedgers.SynthGas, 20)], 100),
        new(SubstanceLedgers.VoidDust,          [(SubstanceLedgers.AeroGel, 50), (SubstanceLedgers.Lithos, 30), (SubstanceLedgers.QuantumLens, 20)], 100),
        new(SubstanceLedgers.DerelictScrap,     [(SubstanceLedgers.Bullder, 50), (SubstanceLedgers.Circuit, 30), (SubstanceLedgers.ArmorPlate, 20)], 100),
        new(SubstanceLedgers.XenoCrystal,       [(SubstanceLedgers.QuantumLens, 40), (SubstanceLedgers.Supercond, 40), (SubstanceLedgers.RadCore, 20)], 100),
        new(SubstanceLedgers.SporeAmber,        [(SubstanceLedgers.Vita, 50), (SubstanceLedgers.Polymer, 30), (SubstanceLedgers.BioGel, 20)], 100),
        new(SubstanceLedgers.TachyonCondensate, [(SubstanceLedgers.HyperFuel, 50), (SubstanceLedgers.QuantumLens, 30), (SubstanceLedgers.Supercond, 20)], 100),
        new(SubstanceLedgers.EntropyShard,      [(SubstanceLedgers.RadCore, 50), (SubstanceLedgers.ArmorPlate, 30), (SubstanceLedgers.HyperFuel, 20)], 100),
    ];
}
