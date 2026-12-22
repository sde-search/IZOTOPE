using Izotope.Core.Simulation;

namespace Izotope.Core.Tests;

public sealed class PerlinNoiseTests
{
    [Fact]
    public void GetValue_returns_between_0_and_100()
    {
        // Фиксированный seed
        var noise = new IntegerPerlinNoise(42);

        for (var y = 0; y < 100; y++)
        {
            for (var x = 0; x < 100; x++)
            {
                var val = noise.GetValue(x * 1000, y * 1000);
                Assert.InRange(val, 0, 100);
            }
        }
    }

    [Fact]
    public void GetValue_is_deterministic()
    {
        var n1 = new IntegerPerlinNoise(123);
        var n2 = new IntegerPerlinNoise(123);

        for (var i = 0; i < 50; i++)
        {
            var x = (long)i * 31337;
            var y = (long)i * 51971;
            Assert.Equal(n1.GetValue(x, y), n2.GetValue(x, y));
        }
    }

    [Fact]
    public void Different_seeds_produce_different_values()
    {
        var n1 = new IntegerPerlinNoise(1);
        var n2 = new IntegerPerlinNoise(2);

        var different = 0;
        for (var i = 0; i < 100; i++)
        {
            if (n1.GetValue(i * 1000, i * 1000) != n2.GetValue(i * 1000, i * 1000))
                different++;
        }

        // Должны отличаться в большинстве точек (не все, случайное совпадение возможно)
        Assert.True(different > 50, $"Only {different}/100 values differ between seeds");
    }

    [Fact]
    public void Noise_is_continuous_across_cell_boundaries()
    {
        var noise = new IntegerPerlinNoise(42);
        const long cell = 1L << 16;
        const long ySample = 12_345;

        for (var cellIndex = -8; cellIndex <= 80; cellIndex++)
        {
            var x = cellIndex * cell;
            var before = noise.GetValue(x - 1, ySample);
            var after = noise.GetValue(x, ySample);
            Assert.True(
                Math.Abs(before - after) <= 2,
                $"Разрыв по X на границе ячейки {cellIndex}: {before} -> {after}");
        }

        const long xSample = 7_777;
        for (var cellIndex = -8; cellIndex <= 80; cellIndex++)
        {
            var y = cellIndex * cell;
            var before = noise.GetValue(xSample, y - 1);
            var after = noise.GetValue(xSample, y);
            Assert.True(
                Math.Abs(before - after) <= 2,
                $"Разрыв по Y на границе ячейки {cellIndex}: {before} -> {after}");
        }

        // Угол четырёх ячеек: все четыре значения должны быть близки.
        var cornerX = 10 * cell;
        var cornerY = 20 * cell;
        var cornerValues = new[]
        {
            noise.GetValue(cornerX - 1, cornerY - 1),
            noise.GetValue(cornerX, cornerY - 1),
            noise.GetValue(cornerX - 1, cornerY),
            noise.GetValue(cornerX, cornerY),
        };
        Assert.True(
            cornerValues.Max() - cornerValues.Min() <= 2,
            $"Разрыв в углу ячейки: {string.Join(", ", cornerValues)}");
    }

    [Fact]
    public void Noise_is_smooth_not_random()
    {
        var noise = new IntegerPerlinNoise(42);

        // Берём 10 соседних точек: они должны быть близки (плавность шума)
        var values = new int[10];
        for (var i = 0; i < 10; i++)
            values[i] = noise.GetValue(i * 100_000, 0);

        var maxDelta = 0;
        for (var i = 1; i < 10; i++)
        {
            var delta = Math.Abs(values[i] - values[i - 1]);
            if (delta > maxDelta) maxDelta = delta;
        }

        // Соседние точки не должны прыгать на >60 (при 0..100 шкале)
        // Если Perlin сломан (белый шум) — прыжки будут >80
        Assert.True(maxDelta < 70, $"Noise too jumpy (maxDelta={maxDelta}), Perlin likely broken");
    }

    [Fact]
    public void Octave_value_is_between_0_and_100()
    {
        var noise = new IntegerPerlinNoise(42);
        for (var i = 0; i < 20; i++)
        {
            var val = noise.GetOctaveValue(i * 1000, i * 1000, 3, 50);
            Assert.InRange(val, 0, 100);
        }
    }

    [Fact]
    public void Fade_is_monotonic()
    {
        // Проверяем, что Fade(t) примерно растёт от 0 до ~FpOne
        // Допускаем небольшие флуктуации из-за fixed-point точности
        var maxSeen = -1;
        var prev = -1;
        var drops = 0;
        for (var t = 0; t < 65536; t += 256)
        {
            var f = CallFade(t);
            if (f > maxSeen) maxSeen = f;
            if (f > prev) prev = f;
            else if (f < prev - 2) drops++;
        }
        // Допускаем не более 2 микро-флуктуаций на всём диапазоне
        Assert.True(drops <= 2, $"Fade has {drops} drops > 2 — numerical instability");

        // Fade(0) ≈ 0
        Assert.InRange(CallFade(0), 0, 10);
        // Fade(FpOne-1) ≈ FpOne
        Assert.InRange(CallFade(65535), 65525, 65536);
    }

    /// <summary>Вызов приватного Fade через рефлексию.</summary>
    private static int CallFade(int t)
    {
        var method = typeof(IntegerPerlinNoise).GetMethod("Fade",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        return (int)method!.Invoke(null, [t])!;
    }
}