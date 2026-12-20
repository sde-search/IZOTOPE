using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Кладёт уже существующие кванты в ячейки чертежа.
/// Стройка берёт их из трюма, генезис — из общего леджера. Метод массу не создаёт.
/// </summary>
public static class EntityCellPlacement
{
    // Issue #19: раскладка кладёт весь Protium 101 в ячейки чертежа (установленный запас), не оставляя свободный fill.
    public static SlotNode Place(
        string blueprintId,
        IReadOnlyList<BlueprintCellRef> cells,
        IReadOnlyDictionary<LedgerId, UInt128> massByLedger)
    {
        var materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal);
        foreach (var (ledger, total) in massByLedger.OrderBy(pair => pair.Key.Value))
        {
            if (total == UInt128.Zero)
                continue;

            var group = cells
                .Where(cell => cell.LedgerId == ledger)
                .OrderBy(cell => cell.Id)
                .ToList();
            if (group.Count == 0)
            {
                throw new InvalidOperationException(
                    $"Lab blueprint {blueprintId} has no cell for ledger {ledger.Value}.");
            }

            var weights = group
                .Select(cell => cell.Mass == UInt128.Zero ? UInt128.One : cell.Mass)
                .ToList();
            var parts = IntegerShareDistributor.DistributeExactParts(total, weights);
            for (var i = 0; i < group.Count; i++)
            {
                if (parts[i] == UInt128.Zero)
                    continue;
                materials["n" + group[i].Id] = new MaterialFill(ledger, parts[i]);
            }
        }

        return new SlotNode
        {
            BlueprintId = blueprintId,
            Materials = materials,
        };
    }
}
