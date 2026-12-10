using Izotope.Core.Constants;

namespace Izotope.Core.Mechanics;

/// <summary>Перевод квантов между двумя счетами TigerBeetle.</summary>
public sealed record TransferEffect(
    AccountId From,
    AccountId To,
    LedgerId Asset,
    UInt128 Amount) : MechanicEffect;
