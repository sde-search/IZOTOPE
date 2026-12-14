using Izotope.Core.Blueprints;
using Izotope.Core.Simulation;

namespace Izotope.Core.Mechanics;

/// <summary>Целочисленный КПД канала по всем ячейкам и свойствам с одним ключом.</summary>
public static class MechanicChannels
{
    public static int EfficiencyPermille(
        IReadOnlyList<MaterialFill> cells,
        IReadOnlyList<GameProperty> properties)
    {
        if (cells.Count == 0 || properties.Count == 0)
            return 0;

        UInt128 useful = UInt128.Zero;
        UInt128 cellsMass = UInt128.Zero;
        foreach (var cell in cells)
        {
            var share = 0;
            foreach (var property in properties)
            {
                foreach (var substance in property.Substances)
                    share = Math.Max(share, SubstanceComposition.FeedSharePermille(cell.LedgerId, substance));
            }

            if (!SubstanceComposition.PassesThreshold(share))
                continue;

            cellsMass += cell.Mass;
            useful += cell.Mass * (UInt128)share / (UInt128)SubstanceComposition.ShareScale;
        }

        return cellsMass == UInt128.Zero
            ? 0
            : (int)(useful * 1000 / cellsMass);
    }

    /// <summary>Свойства строителя с указанным ключом (например, `construction.speed`).</summary>
    public static IReadOnlyList<GameProperty> WithKey(
        IReadOnlyList<GameProperty> properties,
        string key) =>
        properties
            .Where(property => string.Equals(
                PropertyRules.NormalizeKey(property.Reader), key, StringComparison.Ordinal))
            .ToList();
}
