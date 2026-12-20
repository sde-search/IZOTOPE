namespace Izotope.Core.Icons;

/// <summary>
/// Параметры рендера объекта (корабль, станция, контейнер, модуль).
/// </summary>
public sealed class ObjectParams
{
    public required string Base { get; init; } // ship, station, cracker, radar, container, drone
    public int Tier { get; init; } = 2;
    public required string Primary { get; init; }
    public required string Accent { get; init; }
    public string Mode { get; init; } = "none";    // none, working, reconfig, radar_on
    public string Hazard { get; init; } = "none";  // none, radiation, shielded, anomaly
    public string Owner { get; init; } = "none";   // none, ally, hostile
    public int BgIndex { get; init; } = 232;
}

/// <summary>
/// Рендерит пиксельную иконку объекта (32×32).
/// Портировано из docs/idea_icons.html → renderObjectComposite().
/// </summary>
public static class ObjectIcon
{
    private static readonly Dictionary<string, string[]> Shapes = new()
    {
        ["ship"] =
        [
            "......11......",
            ".....1221.....",
            ".....1221.....",
            "....112211....",
            "....111111....",
            "...11122111...",
            "..1111111111..",
            ".111111111111.",
            ".11..1111..11.",
            ".1...1221...1.",
            ".....1111.....",
            "....2....2....",
        ],
        ["station"] =
        [
            ".....1111.....",
            "....122221....",
            "....111111....",
            "..11..11..11..",
            ".121111111121.",
            ".111122221111.",
            ".121111111121.",
            "..11..11..11..",
            "....111111....",
            "....122221....",
            ".....1111.....",
        ],
        ["cracker"] =
        [
            "..1111111111..",
            ".1221....1221.",
            ".121.2..2.121.",
            ".11..1221..11.",
            ".11.121121.11.",
            ".11..1221..11.",
            ".121.2..2.121.",
            ".1221....1221.",
            "..1111111111..",
        ],
        ["radar"] =
        [
            "........22....",
            "......22..2...",
            ".....2..22....",
            "...11.........",
            "..1211........",
            ".122211.......",
            ".1122211......",
            "..111221......",
            "....1111......",
            ".....11.......",
            "...111111.....",
        ],
        ["container"] =
        [
            "..1111111111..",
            ".12222222221.",
            ".12222222221.",
            ".12......21.",
            ".12.2112.21.",
            ".12.2112.21.",
            ".12......21.",
            ".12222222221.",
            ".12222222221.",
            "..1111111111..",
        ],
        ["drone"] =
        [
            "......1111....",
            ".....12221....",
            "....111111....",
            "...12111121...",
            "..1211111121..",
            ".12211111221.",
            ".111111111111.",
            "..1111221111..",
            "...111..111...",
            "....11....11..",
        ],
        ["triangle"] =
        [
            "......11......",
            ".....1221.....",
            ".....1221.....",
            "....112211....",
            "....111111....",
            "...11122111...",
            "...11111111...",
            "..1111111111..",
            "..1122222211..",
            ".111222222111.",
            ".111111111111.",
            "11111111111111",
        ],
    };

    public static IconRgba Render(ObjectParams p)
    {
        var img = new IconRgba();
        img.FillBg(p.BgIndex);

        var pCol = Palette.GetColor(p.Primary);
        var pDark = Palette.GetDark(p.Primary);
        var aCol = Palette.GetColor(p.Accent);

        // Рамка яруса
        DrawTierDots(img, p.Tier, pCol, pDark);

        // Силуэт
        if (Shapes.TryGetValue(p.Base, out var shape))
        {
            var oy = Math.Max(0, (32 - shape.Length) / 2);
            var ox = Math.Max(0, (32 - shape[0].Length) / 2);
            for (var y = 0; y < shape.Length; y++)
            {
                for (var x = 0; x < shape[y].Length; x++)
                {
                    if (shape[y][x] == '1') img.SetPixel(ox + x, oy + y, pCol);
                    if (shape[y][x] == '2') img.SetPixel(ox + x, oy + y, aCol);
                }
            }
        }

        // Tier-точки в левом верхнем углу
        for (var i = 0; i <= p.Tier; i++)
            img.SetPixel(2 + i * 2, 2, 240, 239, 226);

        // Индикатор режима (правый верхний угол)
        if (p.Mode == "working")
            img.HLine(26, 29, 2, 110, 156, 118);
        else if (p.Mode == "reconfig")
        {
            img.HLine(26, 29, 2, 212, 140, 70);
            img.SetPixel(27, 3, 5, 5, 6);
        }
        else if (p.Mode == "radar_on")
        {
            img.SetPixel(29, 2, 240, 239, 226);
            img.SetPixel(27, 2, 240, 239, 226);
            img.SetPixel(29, 4, 240, 239, 226);
            img.SetPixel(26, 4, 240, 239, 226);
        }

        // Индикатор опасности (левый нижний угол)
        if (p.Hazard == "radiation")
        {
            img.SetPixel(3, 26, 184, 74, 74);
            img.SetPixel(5, 26, 184, 74, 74);
            img.SetPixel(4, 27, 212, 140, 70);
            img.SetPixel(4, 28, 184, 74, 74);
        }
        else if (p.Hazard == "shielded")
        {
            img.HLine(2, 6, 26, 91, 115, 184);
            img.VLine(2, 26, 28, 91, 115, 184);
            img.VLine(6, 26, 28, 91, 115, 184);
            img.SetPixel(4, 29, 91, 115, 184);
        }
        else if (p.Hazard == "anomaly")
        {
            img.SetPixel(4, 25, 163, 100, 196);
            img.SetPixel(4, 29, 163, 100, 196);
            img.SetPixel(2, 27, 163, 100, 196);
            img.SetPixel(6, 27, 163, 100, 196);
            img.SetPixel(4, 27, 240, 239, 226);
        }

        // Индикатор принадлежности (правый нижний угол)
        if (p.Owner == "ally")
        {
            img.HLine(26, 29, 29, 110, 156, 118);
            img.VLine(29, 26, 29, 110, 156, 118);
        }
        else if (p.Owner == "hostile")
        {
            img.HLine(26, 29, 29, 184, 74, 74);
            img.VLine(29, 26, 29, 184, 74, 74);
        }

        return img;
    }

    private static void DrawTierDots(IconRgba img, int tier,
        (byte R, byte G, byte B) pCol, (byte R, byte G, byte B) dCol)
    {
        // Простая рамка: угловые точки
        for (var i = 0; i < 3; i++)
        {
            img.SetPixel(1 + i, 1, dCol);
            img.SetPixel(30 - i, 1, dCol);
            img.SetPixel(1 + i, 30, dCol);
            img.SetPixel(30 - i, 30, dCol);
        }
    }
}