using Izotope.Core.Constants;

namespace Izotope.Genesis;

/// <summary>
/// Обобщённый план синтеза: эмиссия, сейф, промежуточные и итоговые массы, энтропия.
/// Не знает, звезда это, планета или корабль.
/// </summary>
public sealed class GenesisSynthesisPlan
{
    public required IReadOnlyDictionary<LedgerId, UInt128> Emission { get; init; }
    public required IReadOnlyDictionary<LedgerId, UInt128> ToVault { get; init; }
    public required IReadOnlyDictionary<LedgerId, UInt128> MintToFreeSpace { get; init; }
    public required IReadOnlyList<(EntityId EntityId, LedgerId Substance, UInt128 Amount)> MintToEntity { get; init; }
    public required IReadOnlyDictionary<LedgerId, UInt128> Entropy { get; init; }
}
