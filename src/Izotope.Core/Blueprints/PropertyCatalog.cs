using Izotope.Core.Constants;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Необязательные примеры свойств. Каталог по умолчанию пуст: автор начинает с чистого листа,
/// а примеры загружаются отдельной командой.
/// </summary>
public static class PropertyCatalog
{
    public static IReadOnlyList<GameProperty> Examples { get; } =
    [
        new()
        {
            Id = "speed",
            Title = "Скорость",
            Reader = "speed",
            Substances = [SubstanceLedgers.Protium],
        },
        new()
        {
            Id = "cargo",
            Title = "Трюм",
            Reader = "cargo",
            Substances = [SubstanceLedgers.Anchor],
        },
        new()
        {
            Id = "tank",
            Title = "Бак",
            Reader = "tank",
            Substances = [SubstanceLedgers.Boundary],
        },
        new()
        {
            Id = "scanner",
            Title = "Сканер",
            Reader = "scanner",
            Substances = [SubstanceLedgers.Signal],
        },
    ];
}
