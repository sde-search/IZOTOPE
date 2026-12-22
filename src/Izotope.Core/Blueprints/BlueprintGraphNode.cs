using System.Text.Json.Serialization;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Ячейка чертежа лаборатории: метка, одно вещество и масса в квантах UInt128.
/// Масса ячейки попадает в слот живого объекта без пересчёта.
/// </summary>
public sealed class BlueprintGraphNode
{
    public required int Id { get; init; }
    public required string Label { get; init; }
    public required uint LedgerId { get; init; }

    /// <summary>Количество вещества в ячейке, кванты. Ноль — ячейка не заполнена.</summary>
    [JsonConverter(typeof(UInt128StringJsonConverter))]
    public UInt128 Mass { get; init; }

    /// <summary>Случайная масса ячейки; используется, когда Mass = 0.</summary>
    public RandomSpec? RandomMass { get; init; }

    /// <summary>Случайный выбор вещества ячейки по тирам; базовый LedgerId остаётся fallback.</summary>
    public RandomSubstanceSpec? RandomSubstance { get; init; }
}
