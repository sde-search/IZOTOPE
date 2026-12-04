using Izotope.Core.Constants;

namespace Izotope.Genesis;

/// <summary>
/// Полный целочисленный план 4-эпохного рождения мира (58 веществ, 4 яруса).
/// </summary>
public sealed class LayeredGenesisPlan
{
    public required IReadOnlyDictionary<LedgerId, UInt128> PrecursorEmission { get; init; }
    public required IReadOnlyDictionary<LedgerId, UInt128> Tier0ToVault { get; init; }
    public required IReadOnlyDictionary<LedgerId, UInt128> PrecursorEntropy { get; init; }

    public required IReadOnlyDictionary<LedgerId, UInt128> Tier1MintToFreeSpace { get; init; }
    public required IReadOnlyDictionary<LedgerId, UInt128> Tier1ToVault { get; init; }
    public required IReadOnlyList<(EntityId EntityId, LedgerId Substance, UInt128 Amount)> Tier1DirectRecipients { get; init; }

    public required IReadOnlyDictionary<LedgerId, UInt128> Tier2MintToFreeSpace { get; init; }
    public required IReadOnlyDictionary<LedgerId, UInt128> Tier2ToVault { get; init; }
    public required IReadOnlyList<(EntityId EntityId, LedgerId Substance, UInt128 Amount)> Tier2DirectRecipients { get; init; }

    public required IReadOnlyList<(EntityId EntityId, LedgerId Substance, UInt128 Amount)> Tier3Recipients { get; init; }
}
