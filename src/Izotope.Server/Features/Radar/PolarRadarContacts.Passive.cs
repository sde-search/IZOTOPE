using System.Globalization;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Izotope.Server.Realtime;

namespace Izotope.Server.Features.Radar;

internal static partial class PolarRadarContacts
{
    private static async Task AddPassiveAsync(
        List<PolarContactDto> result,
        HashSet<long> seen,
        RadarContactQuery query,
        NavigationRepository? navRepo,
        ExploredSectorRepository? exploredRepo,
        RadarOptions options,
        GlyphCodec codec,
        AuthenticatedPlayer player,
        long shipId,
        long x,
        long y,
        long turn,
        CancellationToken ct)
    {
        var radius = Math.Max(0L, options.NearPassiveRadius);
        var box = await query.FindInBoxAsync(x, y, radius, shipId, options.CandidateCap, ct);
        var heard = box.Where(c => RadarSweep.Hears(x, y, c.X, c.Y, radius)).ToList();
        if (exploredRepo != null && heard.Count > 0)
        {
            await exploredRepo.MarkManyExploredAsync(
                heard.Select(c => (c.X, c.Y)).ToList(), player.PlayerId, turn, ct);
        }

        var moving = new List<(int Index, string TemplateName)>();
        foreach (var c in heard)
        {
            if (!seen.Add(c.Id))
                continue;
            var (bearing, distance) = PolarProjection.Compute(x, y, c.X, c.Y);
            var kind = RadarSweep.ContactKind(x, y, c.X, c.Y, c.TemplateName);
            // Неизвестному контакту — координатный глиф точки; известному/своему — объектный.
            var glyph = kind == "unknown"
                ? codec.EncodeStable(c.X, c.Y)
                : codec.EncodeEntity(c.Id);
            var contact = new PolarContactDto
            {
                EntityId = c.Id.ToString(CultureInfo.InvariantCulture),
                Glyph = glyph,
                BearingDeg = bearing,
                Distance = distance,
                Explored = true,
                Kind = kind,
                Source = "passive",
            };
            // Туман: вне точного совпадения kind == "unknown" — не раскрываем имя, цвет, форму и курс.
            if (kind != "unknown")
            {
                var visual = VisualFor(c.TemplateName, c.Id);
                contact = contact with
                {
                    Name = NameOrNull(c.DisplayName),
                    PrimaryColor = visual.PrimaryHex,
                    AccentColor = visual.AccentHex,
                    HasRings = visual.HasRings,
                };
                if (navRepo != null && EntityTemplates.HasCapability(c.TemplateName, EntityCapabilities.CanMove))
                    moving.Add((result.Count, c.TemplateName));
            }
            result.Add(contact);
        }

        if (moving.Count == 0 || navRepo == null)
            return;

        var ids = result
            .Where((contact, index) => moving.Any(item => item.Index == index))
            .Select(contact => long.Parse(contact.EntityId, CultureInfo.InvariantCulture))
            .ToList();
        var nav = await navRepo.GetDetailsByShipIdsAsync(ids, ct);
        foreach (var (index, _) in moving)
        {
            var contact = result[index];
            if (!nav.TryGetValue(long.Parse(contact.EntityId, CultureInfo.InvariantCulture), out var status))
                continue;
            if (status.Mode == "idle")
                continue;
            result[index] = contact with
            {
                InTransit = true,
                HeadingDeg = PolarRadarEndpoint.ResolveHeadingDeg(status, status.X, status.Y),
                // Чужому кораблю не раскрываем targetGlyph/courseMode/speed.
            };
        }
    }
}
