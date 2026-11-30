namespace Izotope.Core.Simulation;

/// <summary>
/// Целочисленные математические операции (без float/double/decimal).
/// </summary>
public static class IntegerMath
{
    /// <summary>
    /// Целочисленный квадратный корень (метод Ньютона).
    /// Для value = 0 возвращает 0. Для больших значений — floor(sqrt(value)).
    /// </summary>
    public static UInt128 Sqrt(UInt128 value)
    {
        if (value <= UInt128.One)
            return value;

        // Начальное приближение: value / 2 (но не меньше 1)
        UInt128 x = value >> 1;
        if (x == 0) x = UInt128.One;

        UInt128 prev;
        do
        {
            prev = x;
            // x = (x + value / x) / 2
            x = (x + value / x) >> 1;
        }
        while (x < prev); // Когда x начинает расти — мы у цели

        // Берём меньшее из prev и x (результат может перескочить на 1)
        return prev < x ? prev : x;
    }

    /// <summary>
    /// Быстрое вычисление квадрата числа (для дистанции).
    /// </summary>
    public static UInt128 Square(long value)
    {
        var abs = value < 0 ? (ulong)(-value) : (ulong)value;
        return new UInt128(0, abs) * new UInt128(0, abs);
    }

    /// <summary>
    /// Проверяет, что сложение двух long не вызовет переполнения long.
    /// Работает с беззнаковым представлением.
    /// </summary>
    public static bool CanAdd(long a, long b)
    {
        if (b > 0 && a > long.MaxValue - b) return false;
        if (b < 0 && a < long.MinValue - b) return false;
        return true;
    }
}