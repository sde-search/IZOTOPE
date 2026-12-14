using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Легаси. Ключа механики scanner нет. Слот "scanner" новая схема не читает.
/// Собирает ScannerSpec напрямую из вещественного состава слота "scanner".
/// Заменяет статическую заглушку ScannerSpec.Basic.
/// </summary>
public sealed class ScannerSpecContributor : IEntityStatContributor
{
    public void Apply(SlotNode root, MaterialTraitRegistry traits, EntityComputedStatsBuilder stats)
    {
        if (!root.Children.TryGetValue("scanner", out var scannerNode))
            return;

        UInt128 circuit = 0, qLens = 0, supercond = 0, xenium = 0, signal = 0, anomaly = 0;

        foreach (var fill in scannerNode.Materials.Values)
        {
            if (fill.LedgerId == SubstanceLedgers.Circuit) circuit += fill.Mass;
            else if (fill.LedgerId == SubstanceLedgers.QuantumLens) qLens += fill.Mass;
            else if (fill.LedgerId == SubstanceLedgers.Supercond) supercond += fill.Mass;
            else if (fill.LedgerId == SubstanceLedgers.Xenium) xenium += fill.Mass;
            else if (fill.LedgerId == SubstanceLedgers.Signal) signal += fill.Mass;
            else if (fill.LedgerId == SubstanceLedgers.Anomaly) anomaly += fill.Mass;
        }

        stats.ScannerSpec = new ScannerSpec(circuit, qLens, supercond, xenium, signal, anomaly);
    }
}
