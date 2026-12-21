using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>Сборка строки реестра веществ с рецептом, характеристиками и признаками шлака.</summary>
internal static class SubstanceLedgerRowFactory
{
    public static SubstanceLedgerRowDto Create(
        LedgerId sub,
        int tier,
        UInt128 created,
        UInt128 free,
        UInt128 vault,
        UInt128 entropy,
        bool balanced)
    {
        return new SubstanceLedgerRowDto
        {
            LedgerId = sub.Value.ToString(CultureInfo.InvariantCulture),
            Name = SubstanceNames.GetName(sub),
            Tier = $"tier{tier}",
            Created = new QuantumMass(created),
            Free = new QuantumMass(free),
            Vault = new QuantumMass(vault),
            Entropy = new QuantumMass(entropy),
            Balanced = balanced,
            Recipe = tier == 0 ? null : BuildRecipe(sub),
            Traits = ToDto(MaterialTraitRegistry.Default.GetTraits(sub)),
            IsSlag = sub == SubstanceLedgers.Slag,
            Spendable = SubstanceComposition.IsSpendableMaterial(sub),
        };
    }

    private static SubstanceRecipeDto? BuildRecipe(LedgerId sub)
    {
        var recipe = RecipeRegistry.GetRecipe(sub);
        if (recipe == null)
            return null;

        var (batch, precursors) = RecipeRegistry.GetExactBatch(sub);
        return new SubstanceRecipeDto
        {
            OutputAmount = recipe.OutputAmount,
            Inputs = recipe.Inputs
                .Select(input => new SubstanceRecipeInputDto
                {
                    LedgerId = input.Substance.Value.ToString(CultureInfo.InvariantCulture),
                    Name = SubstanceNames.GetName(input.Substance),
                    Amount = input.Amount,
                })
                .ToList(),
            Batch = batch.ToString(CultureInfo.InvariantCulture),
            Precursors = precursors
                .OrderBy(pair => pair.Key.Value)
                .Select(pair => new SubstanceRecipePrecursorDto
                {
                    LedgerId = pair.Key.Value.ToString(CultureInfo.InvariantCulture),
                    Name = SubstanceNames.GetName(pair.Key),
                    Amount = pair.Value.ToString(CultureInfo.InvariantCulture),
                })
                .ToList(),
        };
    }

    private static SubstanceTraitsDto ToDto(MaterialTraits traits) => new()
    {
        Density = traits.Density,
        Conductivity = traits.Conductivity,
        ThermalResistance = traits.ThermalResistance,
        Shielding = traits.Shielding,
        EnergyOutput = traits.EnergyOutput,
        QuantumFactor = traits.QuantumFactor,
        BioCompatibility = traits.BioCompatibility,
        DecayPower = traits.DecayPower,
    };
}
