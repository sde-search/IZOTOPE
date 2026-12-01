namespace Izotope.Core.Simulation;

/// <summary>
/// Инвариант одного леджера прекурсора: FREE_SPACE + SYNTHESIS_VAULT + ENTROPY_SINK = эмиссия.
/// </summary>
public static class LedgerConservation
{
    public static bool IsPrecursorConserved(
        UInt128 emitted,
        PostedAmounts freeSpace,
        PostedAmounts vault,
        PostedAmounts entropy)
    {
        if (!freeSpace.NonNegative || !vault.NonNegative || !entropy.NonNegative)
            return false;

        return freeSpace.Balance + vault.Balance + entropy.Balance == emitted;
    }
}
