using Izotope.Core.Constants;

namespace Izotope.Core.Simulation;

/// <summary>
/// Рецепты Яруса 1 (LedgerId 101..112): первичные соединения из Яруса 0.
/// Сумма входов каждого рецепта = 10.
/// </summary>
public static class Tier1Recipes
{
    public static IReadOnlyList<SynthesisRecipe> All { get; } =
    [
        new(SubstanceLedgers.Protium,  [(SubstanceLedgers.Impulse, 7), (SubstanceLedgers.Flow, 3)], 10),
        new(SubstanceLedgers.Aqua,     [(SubstanceLedgers.Flow, 7), (SubstanceLedgers.Bond, 3)], 10),
        new(SubstanceLedgers.Ferrum,   [(SubstanceLedgers.Anchor, 7), (SubstanceLedgers.Boundary, 3)], 10),
        new(SubstanceLedgers.Silicium, [(SubstanceLedgers.Anchor, 6), (SubstanceLedgers.Signal, 4)], 10),
        new(SubstanceLedgers.Carbon,   [(SubstanceLedgers.Bond, 5), (SubstanceLedgers.Anchor, 5)], 10),
        new(SubstanceLedgers.Nebulite, [(SubstanceLedgers.Flow, 8), (SubstanceLedgers.Decay, 2)], 10),
        new(SubstanceLedgers.Plasmite, [(SubstanceLedgers.Impulse, 6), (SubstanceLedgers.Signal, 3), (SubstanceLedgers.Decay, 1)], 10),
        new(SubstanceLedgers.Isotope,  [(SubstanceLedgers.Decay, 6), (SubstanceLedgers.Anchor, 4)], 10),
        new(SubstanceLedgers.Aegis,    [(SubstanceLedgers.Boundary, 6), (SubstanceLedgers.Signal, 4)], 10),
        new(SubstanceLedgers.Catalyst, [(SubstanceLedgers.Bond, 5), (SubstanceLedgers.Impulse, 3), (SubstanceLedgers.Signal, 2)], 10),
        new(SubstanceLedgers.Cryogen,  [(SubstanceLedgers.Flow, 6), (SubstanceLedgers.Boundary, 4)], 10),
        new(SubstanceLedgers.Xenium,   [(SubstanceLedgers.Anomaly, 5), (SubstanceLedgers.Signal, 3), (SubstanceLedgers.Decay, 2)], 10),
    ];
}
