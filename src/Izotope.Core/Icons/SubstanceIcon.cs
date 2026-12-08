using Izotope.Core.Constants;

namespace Izotope.Core.Icons;

/// <summary>
/// Рендерит иконку вещества (32×32) по LedgerId.
/// Алгоритм портирован из docs/idea_icons.html → drawSubstanceGlyph + drawTierFrame.
/// </summary>
public static class SubstanceIcon
{
    /// <summary>Рендерит иконку для любого LedgerId (1..322).</summary>
    public static IconRgba Render(LedgerId ledgerId, int bgIndex = 232)
    {
        var tier = SubstanceLedgers.GetTier(ledgerId);
        var primaryKey = GetPrimaryPrecursor(ledgerId);
        var accentKey = GetAccentPrecursor(ledgerId);

        var img = new IconRgba();
        img.FillBg(bgIndex);

        var pCol = Palette.GetColor(primaryKey);
        var dCol = Palette.GetDark(primaryKey);
        var aCol = Palette.GetColor(accentKey);

        DrawTierFrame(img, tier, pCol, dCol);
        DrawGlyph(img, (int)ledgerId.Value, tier, pCol, aCol);

        return img;
    }

    private static readonly Dictionary<uint, (string Primary, string Accent)> PrecursorMap = new()
    {
        // Ярус 0
        [1] = ("anchor", "anchor"), [2] = ("flow", "flow"),
        [3] = ("bond", "bond"),     [4] = ("boundary", "boundary"),
        [5] = ("impulse", "impulse"), [6] = ("decay", "decay"),
        [7] = ("signal", "signal"), [8] = ("anomaly", "anomaly"),
        // Ярус 1
        [101] = ("impulse", "flow"),    [102] = ("flow", "bond"),
        [103] = ("anchor", "boundary"), [104] = ("anchor", "signal"),
        [105] = ("bond", "anchor"),     [106] = ("flow", "decay"),
        [107] = ("impulse", "signal"),  [108] = ("decay", "anchor"),
        [109] = ("boundary", "signal"), [110] = ("bond", "impulse"),
        [111] = ("flow", "boundary"),   [112] = ("anomaly", "signal"),
        // Ярус 2
        [201] = ("anchor", "boundary"), [202] = ("signal", "impulse"),
        [203] = ("anchor", "decay"),    [204] = ("bond", "flow"),
        [205] = ("bond", "decay"),      [206] = ("impulse", "decay"),
        [207] = ("bond", "boundary"),   [208] = ("flow", "anomaly"),
        [209] = ("decay", "impulse"),   [210] = ("flow", "boundary"),
        [211] = ("flow", "bond"),       [212] = ("flow", "impulse"),
        [213] = ("boundary", "anchor"), [214] = ("signal", "anomaly"),
        [215] = ("impulse", "anomaly"), [216] = ("decay", "anchor"),
        // Ярус 3
        [301] = ("impulse", "decay"),   [302] = ("impulse", "flow"),
        [303] = ("impulse", "boundary"),[304] = ("anchor", "decay"),
        [305] = ("anchor", "flow"),     [306] = ("anchor", "boundary"),
        [307] = ("anchor", "signal"),   [308] = ("decay", "anchor"),
        [309] = ("bond", "flow"),       [310] = ("flow", "boundary"),
        [311] = ("flow", "impulse"),    [312] = ("flow", "bond"),
        [313] = ("impulse", "anomaly"), [314] = ("anchor", "decay"),
        [315] = ("anchor", "signal"),   [316] = ("flow", "bond"),
        [317] = ("signal", "anchor"),   [318] = ("anchor", "boundary"),
        [319] = ("anomaly", "signal"),  [320] = ("bond", "impulse"),
        [321] = ("anomaly", "impulse"), [322] = ("decay", "anomaly"),
    };

    private static string GetPrimaryPrecursor(LedgerId id) =>
        PrecursorMap.TryGetValue(id.Value, out var p) ? p.Primary : "signal";

    private static string GetAccentPrecursor(LedgerId id) =>
        PrecursorMap.TryGetValue(id.Value, out var p) ? p.Accent : "signal";

    private static void DrawTierFrame(IconRgba img, int tier,
        (byte R, byte G, byte B) pCol, (byte R, byte G, byte B) dCol)
    {
        if (tier == 0)
        {
            img.SetPixel(2, 2, dCol); img.SetPixel(3, 2, dCol); img.SetPixel(2, 3, dCol);
            img.SetPixel(29, 2, dCol); img.SetPixel(28, 2, dCol); img.SetPixel(29, 3, dCol);
            img.SetPixel(2, 29, dCol); img.SetPixel(3, 29, dCol); img.SetPixel(2, 28, dCol);
            img.SetPixel(29, 29, dCol); img.SetPixel(28, 29, dCol); img.SetPixel(29, 28, dCol);
        }
        else if (tier == 1)
        {
            img.HLine(10, 21, 3, dCol.R, dCol.G, dCol.B);
            img.HLine(10, 21, 28, dCol.R, dCol.G, dCol.B);
            img.VLine(3, 10, 21, dCol.R, dCol.G, dCol.B);
            img.VLine(28, 10, 21, dCol.R, dCol.G, dCol.B);
            for (var i = 0; i < 7; i++)
            {
                img.SetPixel(3 + i, 10 - i, pCol);
                img.SetPixel(28 - i, 10 - i, pCol);
                img.SetPixel(3 + i, 21 + i, pCol);
                img.SetPixel(28 - i, 21 + i, pCol);
            }
        }
        else if (tier == 2)
        {
            img.HLine(3, 23, 3, pCol.R, pCol.G, pCol.B);
            img.HLine(3, 28, 28, dCol.R, dCol.G, dCol.B);
            img.VLine(3, 3, 28, dCol.R, dCol.G, dCol.B);
            img.VLine(28, 8, 28, dCol.R, dCol.G, dCol.B);
            for (var i = 0; i <= 5; i++)
                img.SetPixel(23 + i, 3 + i, pCol);
        }
        else // tier == 3
        {
            // Приближённая «ломаная порода»
            img.SetPixel(6, 4, dCol); img.SetPixel(7, 4, dCol); img.SetPixel(14, 3, pCol); img.SetPixel(15, 3, pCol);
            img.SetPixel(23, 5, dCol); img.SetPixel(24, 5, dCol); img.SetPixel(27, 11, dCol);
            img.SetPixel(28, 20, dCol); img.SetPixel(23, 27, dCol); img.SetPixel(22, 27, dCol);
            img.SetPixel(12, 28, pCol); img.SetPixel(11, 28, pCol); img.SetPixel(5, 24, dCol);
            img.SetPixel(4, 13, dCol);
        }
    }

    private static uint HashNum(int n)
    {
        var x = (uint)((n ^ 0x45d9f3b) * 0x45d9f3b);
        x = ((x >> 16) ^ x) * 0x45d9f3b;
        return (x >> 16) ^ x;
    }

    private static void DrawGlyph(IconRgba img, int id, int tier,
        (byte R, byte G, byte B) pCol, (byte R, byte G, byte B) aCol)
    {
        var h = HashNum(id * 37 + tier * 13);
        var maxDist = (tier == 0) ? 15 : 13; // 7.5*2, 6.5*2
        for (var y = 0; y < 10; y++)
        {
            for (var x = 0; x < 5; x++)
            {
                var bit = (h >> ((y * 5 + x) % 28)) & 1;
                // dist * 2 для целочисленности
                var dist2 = Math.Abs(x * 2 - 8) + Math.Abs(y * 2 - 9);
                if (bit != 0 && dist2 < maxDist)
                {
                    var col = ((x + y + id) % 4 == 0) ? aCol : pCol;
                    img.SetPixel(11 + x, 11 + y, col);
                    img.SetPixel(20 - x, 11 + y, col);
                }
            }
        }

        img.SetPixel(15, 15, aCol); img.SetPixel(16, 15, aCol);
        img.SetPixel(15, 16, aCol); img.SetPixel(16, 16, aCol);

        for (var t = 0; t < tier; t++)
            img.SetPixel(25 - t * 2, 25, 240, 239, 226);
    }
}