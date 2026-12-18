namespace Izotope.Core.Mechanics;

/// <summary>Пачка переводов, выполняемая одной атомарной Linked-цепочкой.</summary>
public sealed record TransferBatchEffect(IReadOnlyList<TransferEffect> Transfers) : MechanicEffect;
