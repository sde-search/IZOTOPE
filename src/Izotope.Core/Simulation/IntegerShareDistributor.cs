using Izotope.Core.Constants;

namespace Izotope.Core.Simulation;

/// <summary>
/// Целочисленное распределение массы по долям без использования float/double/decimal.
/// Инвариант: сумма распределённых частей + Remainder == totalMass.
/// </summary>
public static class IntegerShareDistributor
{
    /// <summary>
    /// Распределяет totalMass по весам shares.
    /// Возвращает суммы по каждому веществу и неделимый остаток от деления.
    /// </summary>
    public static (IReadOnlyList<(LedgerId Substance, UInt128 Amount)> Parts, UInt128 Remainder) Distribute(
        UInt128 totalMass,
        IReadOnlyList<(LedgerId Substance, ulong Weight)> shares)
    {
        if (shares.Count == 0 || totalMass == UInt128.Zero)
            return ([], totalMass);

        UInt128 totalWeight = UInt128.Zero;
        foreach (var (_, weight) in shares)
            totalWeight += weight;

        if (totalWeight == UInt128.Zero)
            throw new ArgumentException("Sum of share weights must be greater than zero.", nameof(shares));

        var parts = new (LedgerId Substance, UInt128 Amount)[shares.Count];
        UInt128 allocated = UInt128.Zero;

        for (var i = 0; i < shares.Count; i++)
        {
            var (substance, weight) = shares[i];
            var amount = (totalMass * weight) / totalWeight;
            parts[i] = (substance, amount);
            allocated += amount;
        }

        return (parts, totalMass - allocated);
    }

    /// <summary>
    /// Раскладывает неделимый остаток по долям и отдаёт финальный остаток
    /// первому элементу с наибольшим весом, чтобы сумма строго равнялась totalMass.
    /// </summary>
    public static Dictionary<LedgerId, UInt128> DistributeExact(
        UInt128 totalMass,
        IReadOnlyList<(LedgerId Substance, UInt128 Weight)> shares)
    {
        var result = new Dictionary<LedgerId, UInt128>();
        if (shares.Count == 0 || totalMass == UInt128.Zero)
            return result;

        UInt128 totalWeight = UInt128.Zero;
        var primaryIndex = 0;
        UInt128 maxWeight = UInt128.Zero;

        for (var i = 0; i < shares.Count; i++)
        {
            var w = shares[i].Weight;
            totalWeight += w;
            if (w > maxWeight)
            {
                maxWeight = w;
                primaryIndex = i;
            }
        }

        if (totalWeight == UInt128.Zero)
            throw new ArgumentException("Sum of share weights must be greater than zero.", nameof(shares));

        UInt128 allocated = UInt128.Zero;
        foreach (var (substance, weight) in shares)
        {
            var part = (totalMass * weight) / totalWeight;
            if (part > UInt128.Zero)
                result[substance] = result.GetValueOrDefault(substance, UInt128.Zero) + part;
            allocated += part;
        }

        var leftover = totalMass - allocated;
        if (leftover > UInt128.Zero)
        {
            var primary = shares[primaryIndex].Substance;
            result[primary] = result.GetValueOrDefault(primary, UInt128.Zero) + leftover;
        }

        return result;
    }
}
