using Izotope.Core.Constants;

namespace Izotope.Core.Simulation;

/// <summary>
/// Операция перевода между счетами в леджере.
/// </summary>
/// <param name="DebitAccount">Счет списания.</param>
/// <param name="CreditAccount">Счет зачисления.</param>
/// <param name="Amount">Количество квантов.</param>
/// <param name="Flags">Флаги перевода (Linked, etc.).</param>
public readonly record struct TransferOperation(
    AccountId DebitAccount,
    AccountId CreditAccount,
    QuantumMass Amount,
    TransferOperationFlags Flags
);
