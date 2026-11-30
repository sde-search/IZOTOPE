namespace Izotope.Core.Simulation;

/// <summary>
/// Детерминированный целочисленный 2D-шум Перлина на fixed-point арифметике.
/// Все вычисления — в целых числах (int/long). Никаких float/double.
///
/// Внутренняя точность: 1 единица = FP_SHIFT (1 &lt;&lt; 16) для дробной части.
/// Выходное значение: от 0 до 100 включительно (проценты).
/// </summary>
public sealed class IntegerPerlinNoise
{
    private const int FpShift = 16;
    private const int FpOne = 1 << FpShift;

    // Таблица перестановок (255 байт + дубль для борьбы с выходом за границу).
    private readonly int[] _perm;

    /// <summary>
    /// Инициализирует генератор от seed.
    /// </summary>
    public IntegerPerlinNoise(int seed)
    {
        _perm = new int[512];
        var source = new int[256];

        // Заполняем 0..255
        for (var i = 0; i < 256; i++)
            source[i] = i;

        // Перемешиваем от seed
        var rng = new System.Random(seed);
        for (var i = 255; i >= 0; i--)
        {
            var j = rng.Next(i + 1);
            (source[i], source[j]) = (source[j], source[i]);
        }

        // Копируем в 512
        for (var i = 0; i < 512; i++)
            _perm[i] = source[i & 255];
    }

    /// <summary>
    /// Возвращает значение шума в точке (x, y) как целое от 0 до 100.
    /// </summary>
    public int GetValue(long x, long y)
    {
        // Приводим к fixed-point с дробной точностью
        var fx = x << FpShift;
        var fy = y << FpShift;

        // Определяем ячейку
        var ix = (int)(x & 0x7FFFFFFF);
        var iy = (int)(y & 0x7FFFFFFF);

        // Дробная часть внутри ячейки (0..FpOne)
        var dx = (int)((fx & (FpOne - 1))); // fx - ix * FpOne
        var dy = (int)((fy & (FpOne - 1)));

        // Плавная кривая: 6t^5 - 15t^4 + 10t^3
        var u = Fade(dx);
        var v = Fade(dy);

        // Хэши углов ячейки
        var aa = _perm[_perm[ix] + iy];
        var ab = _perm[_perm[ix] + iy + 1];
        var ba = _perm[_perm[ix + 1] + iy];
        var bb = _perm[_perm[ix + 1] + iy + 1];

        // Линейная интерполяция градиентов
        var x1 = Lerp(Grad(aa, dx, dy), Grad(ba, dx - FpOne, dy), u);
        var x2 = Lerp(Grad(ab, dx, dy - FpOne), Grad(bb, dx - FpOne, dy - FpOne), u);
        var value = Lerp(x1, x2, v);

        // Нормализуем: value в диапазоне [-FpOne, FpOne] -> [0, 100]
        // clamp к [0, 100]
        var normalized = (value + FpOne) * 100L / (2L * FpOne);

        if (normalized < 0) return 0;
        if (normalized > 100) return 100;
        return (int)normalized;
    }

    /// <summary>
    /// Многоктавный шум: сумма нескольких октав с уменьшающейся амплитудой.
    /// </summary>
    public int GetOctaveValue(long x, long y, int octaves, int persistencePercent)
    {
        var total = 0L;
        var amplitude = 100L; // начальная амплитуда в процентах
        var maxValue = 0L;

        var cx = x;
        var cy = y;

        for (var o = 0; o < octaves; o++)
        {
            total += GetValue(cx, cy) * amplitude;
            maxValue += amplitude * 100;

            amplitude = amplitude * persistencePercent / 100;
            cx <<= 1;
            cy <<= 1;
        }

        if (maxValue == 0) return 0;

        var result = total * 100 / maxValue;
        if (result < 0) return 0;
        if (result > 100) return 100;
        return (int)result;
    }

    private static int Fade(int t)
    {
        // 6t^5 - 15t^4 + 10t^3 в fixed-point
        // t in [0, FpOne)
        // Используем long для промежуточных значений, чтобы избежать переполнения
        var t2 = (long)t * t >> FpShift;          // t^2
        var t3 = t2 * t >> FpShift;               // t^3
        var t4 = t3 * t >> FpShift;               // t^4 (может быть неточным из-за потери)
        var t5 = t4 * t >> FpShift;               // t^5

        // 6t^5: 6 = 6 * FpOne в FP
        var term1 = 6L * t5;
        // 15t^4
        var term2 = 15L * t4;
        // 10t^3
        var term3 = 10L * t3;

        var result = term1 - term2 + term3;

        // Нормализуем обратно в FP
        return (int)(result >> FpShift);
    }

    private static int Lerp(int a, int b, int t)
    {
        // a + (b - a) * t / FpOne
        return a + (int)((long)(b - a) * t >> FpShift);
    }

    private static int Grad(int hash, int dx, int dy)
    {
        // 8 направлений градиента
        return (hash & 3) switch
        {
            0 => dx,        // +x
            1 => -dx,       // -x
            2 => dy,        // +y
            _ => -dy        // -y
        };
    }
}