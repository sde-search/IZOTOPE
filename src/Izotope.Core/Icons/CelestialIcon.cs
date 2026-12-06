namespace Izotope.Core.Icons;

/// <summary>
/// Параметры рендера небесного тела.
/// </summary>
public sealed class CelestialParams
{
    public required string Kind { get; init; }
    public int Radius { get; init; } = 9;
    public required string Primary { get; init; }
    public required string Accent { get; init; }
    public string Pattern { get; init; } = "bands";
    public string Rings { get; init; } = "none";
    public string Glow { get; init; } = "none";
    public int Seed { get; init; } = 42;
    public int BgIndex { get; init; } = 232;
}

/// <summary>
/// Рендерит 32×32 иконку небесного тела (звезда/планета/аномалия).
/// Pure integer arithmetic — никаких float/double/decimal.
/// </summary>
public static class CelestialIcon
{
    // Центр иконки: смещение 15.5 → 31 в полупикселях (x2)
    private const int Cx = 31;
    private const int Cy = 31;

    public static IconRgba Render(CelestialParams p)
    {
        var img = new IconRgba();
        img.FillBg(p.BgIndex);

        var pR = Palette.GetColor(p.Primary);
        var pL = Palette.GetLight(p.Primary);
        var pD = Palette.GetDark(p.Primary);
        var aR = Palette.GetColor(p.Accent);
        var aL = Palette.GetLight(p.Accent);
        var aD = Palette.GetDark(p.Accent);

        var rsq = (long)p.Radius * p.Radius * 4; // в полупикселях: r*2, squared

        // 1. Glow (корона)
        if (p.Glow != "none")
        {
            var glowR2 = p.Glow == "strong" ? (p.Radius + 3) * 2 : (p.Radius + 1) * 2;
            var glowRsq = glowR2 * glowR2;
            for (var y = 0; y < 32; y++)
            {
                for (var x = 0; x < 32; x++)
                {
                    var dx = x * 2 - Cx;
                    var dy = y * 2 - Cy;
                    var dsq = dx * dx + dy * dy;
                    if (dsq > rsq && dsq <= glowRsq)
                    {
                        if (p.Glow == "strong" && ((x + y) % 2 == 0 || dsq <= (p.Radius * 2 + 2) * (p.Radius * 2 + 2)))
                            img.SetPixel(x, y, pR);
                        else if (p.Glow == "subtle" && (x + y) % 2 == 0)
                            img.SetPixel(x, y, pD);
                    }
                }
            }
        }

        // 2. Flares для звёзд
        if (p.Pattern == "flares")
        {
            var maxLen = p.Radius + 4;
            for (var i = p.Radius; i <= maxLen; i++)
            {
                var col = i == p.Radius ? aL : pR;
                img.SetPixel(15, 15 - i, col); img.SetPixel(16, 15 - i, col);
                img.SetPixel(15, 16 + i, col); img.SetPixel(16, 16 + i, col);
                img.SetPixel(15 - i, 15, col); img.SetPixel(15 - i, 16, col);
                img.SetPixel(16 + i, 15, col); img.SetPixel(16 + i, 16, col);
            }
        }

        // 3. Кольца (задняя часть)
        DrawRingsInt(img, p, aR, aL, rsq, isFront: false);

        // 4. Сфера
        for (var y = 0; y < 32; y++)
        {
            for (var x = 0; x < 32; x++)
            {
                var dx = x * 2 - Cx;
                var dy = y * 2 - Cy;
                var dsq = dx * dx + dy * dy;
                if (dsq > rsq) continue;

                var r8 = p.Radius * 2; // r в полупикселях

                if (p.Kind == "anomaly")
                {
                    var innerR = r8 * 58 / 100;
                    var midR = r8 * 82 / 100;
                    if (dsq < innerR * innerR) img.SetPixel(x, y, 5, 5, 6);
                    else if (dsq < midR * midR) img.SetPixel(x, y, pD);
                    else img.SetPixel(x, y, aL);
                    continue;
                }

                if (p.Kind == "star")
                {
                    var h = (uint)((x * 31 + y * 17 + p.Seed) & 0x7FFFFFFF);
                    h = ((h ^ 0x45d9f3b) * 0x45d9f3b);
                    h = ((h >> 16) ^ h) * 0x45d9f3b;
                    var n = ((h >> 16) ^ h) & 7;
                    var coreR = r8 * 45 / 100;
                    var midR = r8 * 80 / 100;
                    if (dsq < coreR * coreR) img.SetPixel(x, y, aL);
                    else if (dsq < midR * midR) img.SetPixel(x, y, n == 0 ? aL : pL);
                    else img.SetPixel(x, y, pR);
                    continue;
                }

                // Планеты: 3-тоновое освещение
                var light = (-dx - dy) * 100 / (r8 * 145 / 100);
                byte rr, gg, bb;
                if (light > 32) { rr = pL.R; gg = pL.G; bb = pL.B; }
                else if (light < -25) { rr = pD.R; gg = pD.G; bb = pD.B; }
                else { rr = pR.R; gg = pR.G; bb = pR.B; }

                if (p.Pattern == "bands")
                {
                    var band = ((y + (p.Seed % 5)) / 2) % 3;
                    if (band == 1) { rr = aD.R; gg = aD.G; bb = aD.B; }
                    if (band == 2 && light > 20) { rr = aL.R; gg = aL.G; bb = aL.B; }
                }
                else if (p.Pattern == "craters")
                {
                    var h = (uint)((x / 2) * 73 + (y / 2) * 151 + p.Seed);
                    h = ((h ^ 0x45d9f3b) * 0x45d9f3b);
                    h = ((h >> 16) ^ h) * 0x45d9f3b;
                    var hv = (h >> 16) ^ h;
                    if ((hv & 15) == 0 && dsq < (r8 - 2) * (r8 - 2)) { rr = pD.R; gg = pD.G; bb = pD.B; }
                    else if ((hv & 31) == 1 && dsq < (r8 - 3) * (r8 - 3)) { rr = aR.R; gg = aR.G; bb = aR.B; }
                }
                else if (p.Pattern == "continents")
                {
                    var h = (uint)((x / 3) * 97 + (y / 3) * 53 + p.Seed);
                    h = ((h ^ 0x45d9f3b) * 0x45d9f3b);
                    h = ((h >> 16) ^ h) * 0x45d9f3b;
                    var hv = (h >> 16) ^ h;
                    if ((hv & 3) == 0 && light < -25) { rr = aD.R; gg = aD.G; bb = aD.B; }
                    else if ((hv & 3) == 0) { rr = aR.R; gg = aR.G; bb = aR.B; }
                }

                img.SetPixel(x, y, rr, gg, bb);
            }
        }

        // 5. Кольца (передняя часть)
        DrawRingsInt(img, p, aR, aL, rsq, isFront: true);

        return img;
    }

    private static void DrawRingsInt(IconRgba img, CelestialParams p,
        (byte R, byte G, byte B) accent, (byte R, byte G, byte B) aLight,
        long rsq, bool isFront)
    {
        if (p.Rings == "none") return;
        var rx = p.Rings == "wide" ? p.Radius + 5 : p.Radius + 4;
        var ry = p.Radius * 36 / 100;
        if (ry < 3) ry = 3;
        var rx2 = rx * rx;
        var ry2 = ry * ry;
        var rDiff = p.Rings == "wide" ? 2 : 1;

        for (var y = 0; y < 32; y++)
        {
            for (var x = 0; x < 32; x++)
            {
                var dx = x * 2 - Cx;
                var dy = y * 2 - Cy;
                // Поворот ~20 градусов: целочисленный
                var rotX = dx * 94 / 100 + dy * 34 / 100;
                var rotY = -dx * 34 / 100 + dy * 94 / 100;
                if (rotY < 0 && isFront) continue;
                if (rotY >= 0 && !isFront) continue;

                // Проверка эллипса: (rotX/rx)² + (rotY/ry)² ≈ 1
                // scaled by 10000: rotX²*ry² + rotY²*rx² ≈ rx²*ry² (± tolerance)
                var left = (long)rotX * rotX * ry2 + (long)rotY * rotY * rx2;
                var right = rx2 * ry2;
                var tol = rx2 * rDiff * 2;
                if (left >= right - tol && left <= right + tol)
                {
                    var isInner = left < right;
                    var col = isInner ? aLight : accent;
                    img.SetPixel(x, y, col);
                }
            }
        }
    }
}