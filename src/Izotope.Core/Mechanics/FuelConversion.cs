using Izotope.Core.Constants;

namespace Izotope.Core.Mechanics;

/// <summary>Единый эффект 1:1 на счетах той же сущности (полёт, крафт, прочий расход).</summary>
public static class FuelConversion
{
    // Issue #9: один ConvertSubstanceEffect вместо копий перевода
    public static ConvertSubstanceEffect SameEntity(
        EntityId entity,
        LedgerId from,
        LedgerId to,
        UInt128 amount,
        string? idempotencyKey = null) =>
        new(entity, from, to, amount, idempotencyKey);
}
