namespace Izotope.Server.Features.Icons;

/// <summary>
/// Детерминированный процедурный портрет 64×64 (химерный силуэт по seed = playerId),
/// порт прототипа docs/izotope-portraits.html. Генерирует валидный PNG без внешних ассетов.
/// </summary>
public static class PortraitRenderer
{
    public const int Size = 64;
    private const int BaseSize = 32;

    private readonly record struct Color(byte R, byte G, byte B);

    private static readonly Color[] Precursors =
    [
        new(212, 140, 70),   // anchor
        new(78, 139, 201),   // flow
        new(110, 156, 118),  // bond
        new(139, 129, 120),  // boundary
        new(216, 154, 60),   // impulse
        new(184, 74, 74),    // decay
        new(240, 239, 226),  // signal
        new(163, 100, 196),  // anomaly
    ];

    public static byte[] RenderPng(long playerId) => PortraitPngEncoder.Encode(RenderRgba(playerId), Size, Size);

    public static byte[] RenderRgba(long playerId)
    {
        var rand = new SplitMix64(unchecked((ulong)playerId * 0x9E3779B97F4A7C15UL + 0x517CC1B727220A95UL));
        var primary = Precursors[rand.NextInt(Precursors.Length)];
        var accent = Precursors[rand.NextInt(Precursors.Length)];
        if (Same(primary, accent))
            accent = Precursors[(Array.IndexOf(Precursors, primary) + 3) % Precursors.Length];
        var detailColor = Precursors[rand.NextInt(Precursors.Length)];
        var arch = rand.NextInt(6);
        var archB = rand.NextInt(6);
        var asym = rand.NextInt(3) == 0;
        var bgBase = (byte)(8 + rand.NextInt(10));

        var mask = BuildMask(arch, archB, rand, asym);
        var baseRgba = new byte[BaseSize * BaseSize * 4];

        for (var y = 0; y < BaseSize; y++)
        {
            for (var x = 0; x < BaseSize; x++)
            {
                var idx = (y * BaseSize + x) * 4;
                var checker = ((x / 2 + y / 2) & 1) == 0 ? 0 : 3;
                var bg = new Color((byte)Math.Min(255, bgBase + checker + (x * 2) % 5), (byte)(bgBase + 3 + checker), (byte)(bgBase + 8 + checker));
                var v = mask[y, x];
                if (v == 0)
                {
                    Write(baseRgba, idx, bg);
                    continue;
                }

                var pal = v == 2 ? accent : primary;
                if (archB >= 0 && y > 16 && v == 1 && arch != archB)
                    pal = accent;
                var edge = x == 0 || y == 0 || x == BaseSize - 1 || y == BaseSize - 1
                    || mask[y - 1, x] == 0 || mask[y + 1, x] == 0
                    || mask[y, x - 1] == 0 || mask[y, x + 1] == 0;
                var light = (15 - x) * 0.07 + (13 - y) * 0.07;
                var col = edge
                    ? Darken(pal, 0.55)
                    : light > 0.38
                        ? Lighten(pal, 45)
                        : light < -0.42 || rand.NextInt(17) == 0
                            ? Darken(pal, 0.72)
                            : pal;
                Write(baseRgba, idx, col);
            }
        }

        DrawFace(baseRgba, arch, detailColor, accent, rand);
        DrawAppendage(baseRgba, arch, primary, accent, detailColor, rand);

        // Небольшой уникальный штрих по seed (чтобы портреты разных id гарантированно различались).
        for (var i = 0; i < 4; i++)
        {
            var px = rand.NextInt(BaseSize - 4) + 2;
            var py = 27 + rand.NextInt(4);
            Write(baseRgba, (py * BaseSize + px) * 4, i % 2 == 0 ? accent : detailColor);
        }

        return Upscale(baseRgba);
    }

    private static byte[,] BuildMask(int arch, int archB, SplitMix64 rand, bool asym)
    {
        var mask = new byte[BaseSize, BaseSize];
        for (var y = 0; y < BaseSize; y++)
        {
            for (var x = 0; x < 16; x++)
            {
                var buildArch = y > 17 && arch != archB ? archB : arch;
                var v = InsideArch(buildArch, x, y, rand);
                if (v > 0)
                {
                    var value = y > 17 && arch != archB ? (byte)2 : (byte)1;
                    mask[y, x] = value;
                    if (!asym)
                        mask[y, BaseSize - 1 - x] = value;
                    else if (rand.NextInt(13) == 0)
                        mask[y, BaseSize - 1 - x] = 0;
                }
            }
        }
        return mask;
    }

    private static byte InsideArch(int arch, int x, int y, SplitMix64 rand)
    {
        var dx = x - 15.5;
        var dy = y - 15.0;
        switch (arch)
        {
            case 0: // beast
                if (y >= 21 && y < 32 && Math.Abs(dx) <= 11 - (y - 21) * 0.25) return 1;
                if (Math.Pow(dx / 8.5, 2) + Math.Pow((y - 13.5) / 9.5, 2) <= 1.0) return 1;
                if (y >= 4 && y <= 9 && x >= 8 && x <= 12 - (y - 4) / 2) return 2;
                return 0;
            case 1: // avian
                if (y >= 22 && y < 32 && Math.Abs(dx) <= 5 + (y - 22) * 0.9) return 1;
                if (Math.Pow(dx / 6.5, 2) + Math.Pow((y - 12.5) / 7.5, 2) <= 1.0) return 1;
                if (y >= 5 && y <= 9 && x >= 12 && x <= 15) return 2;
                return 0;
            case 2: // fish
                if (Math.Pow(dx / 9.2, 2) + Math.Pow((y - 16.0) / 8.5, 2) <= 1.0) return 1;
                if (y >= 13 && y <= 21 && x < 7 && ((x + y) & 1) == 0) return 2;
                if (x >= 14 && x <= 16 && y >= 4 && y <= 7) return 2;
                return 0;
            case 3: // cyborg
                if (y >= 7 && y <= 22 && Math.Abs(dx) <= 6.5 - (y < 10 ? 10 - y : 0)) return 1;
                if (y >= 23 && y < 32 && Math.Abs(dx) <= 11) return 2;
                return 0;
            case 4: // void eye
                if (Math.Abs(dx) + Math.Abs(dy) <= 10.5 && Math.Abs(dx) + Math.Abs(dy) >= 6.5) return 1;
                if (Math.Abs(dx) + Math.Abs(dy) <= 3.2) return 2;
                return 0;
            default: // swarm / anomaly
                if (Math.Pow(dx / 7.0, 2) + Math.Pow(dy / 8.0, 2) <= 1.0) return 1;
                if (rand.NextInt(11) == 0 && Math.Abs(dx) < 12 && Math.Abs(dy) < 12) return 2;
                return 0;
        }
    }

    private static void DrawFace(byte[] rgba, int arch, Color detail, Color accent, SplitMix64 rand)
    {
        // Глаза
        var eyeY = arch == 2 ? 13 : 12;
        if (arch == 3)
        {
            for (var x = 10; x <= 21; x++)
                SetBase(rgba, x, eyeY, x % 3 == 0 ? detail : accent);
        }
        else if (arch == 4)
        {
            for (var dy = -1; dy <= 1; dy++)
                for (var dx = -1; dx <= 1; dx++)
                    SetBase(rgba, 15 + dx, eyeY + 1 + dy, dx == 0 && dy == 0 ? detail : accent);
        }
        else
        {
            SetBase(rgba, 11, eyeY, detail);
            SetBase(rgba, 12, eyeY + 1, accent);
            SetBase(rgba, 20, eyeY, detail);
            SetBase(rgba, 19, eyeY + 1, accent);
            if (arch == 5)
            {
                for (var i = 0; i < 4; i++)
                    SetBase(rgba, 7 + rand.NextInt(18), 7 + rand.NextInt(12), accent);
            }
        }

        // Рот / клюв / жабры
        if (arch == 1)
        {
            for (var x = 14; x <= 17; x++) SetBase(rgba, x, 17, detail);
            SetBase(rgba, 15, 18, accent);
            SetBase(rgba, 16, 18, accent);
        }
        else if (arch == 2)
        {
            for (var i = 0; i < 3; i++)
            {
                SetBase(rgba, 8, 16 + i * 2, Darken(detail, 0.4));
                SetBase(rgba, 23, 16 + i * 2, Darken(detail, 0.4));
            }
        }
        else if (arch != 4)
        {
            for (var x = 13; x <= 18; x++) SetBase(rgba, x, 19, Darken(detail, 0.35));
            SetBase(rgba, 14, 20, detail);
            SetBase(rgba, 17, 20, detail);
        }
    }

    private static void DrawAppendage(byte[] rgba, int arch, Color primary, Color accent, Color detail, SplitMix64 rand)
    {
        if (arch == 1 || arch == 2)
        {
            for (var i = 0; i < 5; i++)
            {
                for (var y = 10 + i; y <= 15 - i; y++)
                {
                    SetBase(rgba, 3 + i, y, i % 2 == 0 ? accent : primary);
                    SetBase(rgba, 28 - i, y, i % 2 == 0 ? accent : primary);
                }
            }
        }
        else if (arch == 0)
        {
            for (var i = 0; i < 5; i++)
            {
                SetBase(rgba, 9 + i / 2, 5 - i, i > 2 ? detail : accent);
                SetBase(rgba, 22 - i / 2, 5 - i, i > 2 ? detail : accent);
            }
        }
        else if (arch == 4)
        {
            for (var y = 0; y < 32; y++)
                for (var x = 0; x < 32; x++)
                {
                    var d = Math.Sqrt(Math.Pow((x - 15.5) / 12.5, 2) + Math.Pow((y - 14.5) / 11.5, 2));
                    if (Math.Abs(d - 1.0) < 0.07 && (x + y) % 2 == 0)
                        SetBase(rgba, x, y, accent);
                }
        }
        else if (arch == 5)
        {
            for (var i = 0; i < 14; i++)
                SetBase(rgba, 2 + rand.NextInt(28), 2 + rand.NextInt(28), i % 2 == 0 ? accent : detail);
        }
    }

    private static byte[] Upscale(byte[] baseRgba)
    {
        var output = new byte[Size * Size * 4];
        for (var y = 0; y < BaseSize; y++)
        {
            for (var x = 0; x < BaseSize; x++)
            {
                var src = (y * BaseSize + x) * 4;
                for (var dy = 0; dy < 2; dy++)
                {
                    for (var dx = 0; dx < 2; dx++)
                    {
                        var dst = ((y * 2 + dy) * Size + x * 2 + dx) * 4;
                        output[dst] = baseRgba[src];
                        output[dst + 1] = baseRgba[src + 1];
                        output[dst + 2] = baseRgba[src + 2];
                        output[dst + 3] = 255;
                    }
                }
            }
        }
        return output;
    }

    private static void SetBase(byte[] rgba, int x, int y, Color color)
    {
        if (x < 0 || x >= BaseSize || y < 0 || y >= BaseSize) return;
        var idx = (y * BaseSize + x) * 4;
        Write(rgba, idx, color);
    }

    private static void Write(byte[] rgba, int idx, Color color)
    {
        rgba[idx] = color.R;
        rgba[idx + 1] = color.G;
        rgba[idx + 2] = color.B;
        rgba[idx + 3] = 255;
    }

    private static Color Lighten(Color c, int amount) =>
        new((byte)Math.Min(255, c.R + amount), (byte)Math.Min(255, c.G + amount), (byte)Math.Min(255, c.B + amount));

    private static Color Darken(Color c, double factor) =>
        new((byte)(c.R * factor), (byte)(c.G * factor), (byte)(c.B * factor));

    private static bool Same(Color a, Color b) => a.R == b.R && a.G == b.G && a.B == b.B;

    private struct SplitMix64
    {
        private ulong _state;

        public SplitMix64(ulong seed) => _state = seed == 0 ? 1UL : seed;

        public ulong Next()
        {
            _state += 0x9E3779B97F4A7C15UL;
            var z = _state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        public int NextInt(int max) => (int)(Next() % (ulong)Math.Max(1, max));
    }
}
