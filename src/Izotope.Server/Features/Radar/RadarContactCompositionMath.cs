using Izotope.Core.Storage;
using Izotope.Server.Realtime;

namespace Izotope.Server.Features.Radar;

/// <summary>Разбор состава сущности для карточки открытой цели (без БД и без сырых координат).</summary>
internal static class RadarContactCompositionMath
{
    public static (string TotalMass, IReadOnlyList<RadarContactSubstanceDto> Composition, IReadOnlyList<int> Tiers)
        Build(WorldEntityRecord record) => RadarCompositionSnapshotBuilder.Build(record);
}
