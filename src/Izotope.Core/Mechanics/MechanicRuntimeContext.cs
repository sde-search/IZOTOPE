using Izotope.Core.Blueprints;
using Izotope.Core.Constants;

namespace Izotope.Core.Mechanics;

/// <summary>Контекст механики на часовом тике: сущность, состояние, ход, мир и все её свойства.</summary>
public sealed class MechanicRuntimeContext
{
    public required MechanicContext Context { get; init; }
    public required EntityId EntityId { get; init; }
    public string? BlueprintId { get; init; }
    public string StateJson { get; init; } = "{}";
    public long Turn { get; init; }
    public long DtSeconds { get; init; } = 3600;
    public long AgingIntervalSeconds { get; init; }
    public required IWorldView World { get; init; }

    /// <summary>Все свойства строителя (для чтения каналов construction.speed/slow).</summary>
    public IReadOnlyList<GameProperty> AllProperties { get; init; } = [];

    /// <summary>Все ячейки строителя, а не только кормящие активное свойство.</summary>
    public IReadOnlyList<MaterialFill> AllCells { get; init; } = [];

    /// <summary>Источник чертежей: цель постройки, её состав и свойства.</summary>
    public IBlueprintView Blueprints { get; init; } = EmptyBlueprintView.Instance;

    public IRandomizer Randomizer { get; init; } = Izotope.Core.Mechanics.Randomizer.Default;
    public ulong Seed { get; init; }

    /// <summary>Ключи механик, реализующих ISpeedLaw (для проверки свойства speed у сущности).</summary>
    public IReadOnlyList<string> SpeedLawKeys { get; init; } = ["speed"];
}
