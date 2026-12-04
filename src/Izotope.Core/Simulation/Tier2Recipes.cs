using Izotope.Core.Constants;

namespace Izotope.Core.Simulation;

/// <summary>
/// Рецепты Яруса 2 (LedgerId 201..216): промышленные материалы из Яруса 1.
/// Сумма входов каждого рецепта = 10.
/// </summary>
public static class Tier2Recipes
{
    public static IReadOnlyList<SynthesisRecipe> All { get; } =
    [
        new(SubstanceLedgers.Bullder,     [(SubstanceLedgers.Ferrum, 6), (SubstanceLedgers.Aegis, 3), (SubstanceLedgers.Carbon, 1)], 10),
        new(SubstanceLedgers.Circuit,     [(SubstanceLedgers.Silicium, 5), (SubstanceLedgers.Catalyst, 3), (SubstanceLedgers.Plasmite, 2)], 10),
        new(SubstanceLedgers.Lithos,      [(SubstanceLedgers.Ferrum, 6), (SubstanceLedgers.Silicium, 3), (SubstanceLedgers.Isotope, 1)], 10),
        new(SubstanceLedgers.Substrate,   [(SubstanceLedgers.Carbon, 4), (SubstanceLedgers.Aqua, 4), (SubstanceLedgers.Silicium, 2)], 10),
        new(SubstanceLedgers.Vita,        [(SubstanceLedgers.Carbon, 4), (SubstanceLedgers.Aqua, 3), (SubstanceLedgers.Catalyst, 2), (SubstanceLedgers.Isotope, 1)], 10),
        new(SubstanceLedgers.Helios,      [(SubstanceLedgers.Plasmite, 5), (SubstanceLedgers.Protium, 3), (SubstanceLedgers.Isotope, 2)], 10),
        new(SubstanceLedgers.Polymer,     [(SubstanceLedgers.Carbon, 6), (SubstanceLedgers.Cryogen, 4)], 10),
        new(SubstanceLedgers.Supercond,   [(SubstanceLedgers.Silicium, 4), (SubstanceLedgers.Cryogen, 4), (SubstanceLedgers.Xenium, 2)], 10),
        new(SubstanceLedgers.RadCore,     [(SubstanceLedgers.Isotope, 6), (SubstanceLedgers.Plasmite, 3), (SubstanceLedgers.Aegis, 1)], 10),
        new(SubstanceLedgers.AeroGel,     [(SubstanceLedgers.Nebulite, 5), (SubstanceLedgers.Aegis, 3), (SubstanceLedgers.Silicium, 2)], 10),
        new(SubstanceLedgers.BioGel,      [(SubstanceLedgers.Aqua, 5), (SubstanceLedgers.Carbon, 3), (SubstanceLedgers.Catalyst, 2)], 10),
        new(SubstanceLedgers.SynthGas,    [(SubstanceLedgers.Nebulite, 6), (SubstanceLedgers.Protium, 4)], 10),
        new(SubstanceLedgers.ArmorPlate,  [(SubstanceLedgers.Ferrum, 5), (SubstanceLedgers.Aegis, 4), (SubstanceLedgers.Xenium, 1)], 10),
        new(SubstanceLedgers.QuantumLens, [(SubstanceLedgers.Silicium, 5), (SubstanceLedgers.Xenium, 3), (SubstanceLedgers.Aegis, 2)], 10),
        new(SubstanceLedgers.HyperFuel,   [(SubstanceLedgers.Protium, 6), (SubstanceLedgers.Plasmite, 3), (SubstanceLedgers.Xenium, 1)], 10),
        new(SubstanceLedgers.Slag,        [(SubstanceLedgers.Protium, 10)], 10),
    ];
}
