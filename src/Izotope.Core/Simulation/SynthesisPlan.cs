using Izotope.Core.Constants;

namespace Izotope.Core.Simulation;

/// <summary>
/// Точный целочисленный план синтеза соединения из прекурсоров.
/// Инварианты:
/// - ProducedAmount + RemainderAmount == RequestedAmount;
/// - сумма PrecursorsToVault == ProducedAmount;
/// - сумма PrecursorsToEntropy == RemainderAmount.
/// </summary>
public sealed class SynthesisPlan
{
    public LedgerId Compound { get; }
    public UInt128 RequestedAmount { get; }
    public UInt128 BatchSize { get; }
    public UInt128 ProducedAmount { get; }
    public UInt128 RemainderAmount { get; }
    public IReadOnlyDictionary<LedgerId, UInt128> PrecursorsToVault { get; }
    public IReadOnlyDictionary<LedgerId, UInt128> PrecursorsToEntropy { get; }

    public SynthesisPlan(
        LedgerId compound,
        UInt128 requestedAmount,
        UInt128 batchSize,
        UInt128 producedAmount,
        UInt128 remainderAmount,
        IReadOnlyDictionary<LedgerId, UInt128> precursorsToVault,
        IReadOnlyDictionary<LedgerId, UInt128> precursorsToEntropy)
    {
        Compound = compound;
        RequestedAmount = requestedAmount;
        BatchSize = batchSize;
        ProducedAmount = producedAmount;
        RemainderAmount = remainderAmount;
        PrecursorsToVault = precursorsToVault;
        PrecursorsToEntropy = precursorsToEntropy;
    }
}
