using Izotope.Core.Constants;

namespace Izotope.Core.Blueprints;

/// <summary>Встроенные свойства, у которых уже есть читатель в игре.</summary>
public static class PropertyCatalog
{
    public static IReadOnlyList<GameProperty> BuiltIn { get; } =
    [
        new()
        {
            Id = "speed",
            Title = "Скорость",
            BuiltIn = true,
            Reader = "speed",
            Substances = [SubstanceLedgers.Protium],
        },
        new()
        {
            Id = "cargo",
            Title = "Трюм",
            BuiltIn = true,
            Reader = "cargo",
            Substances = [SubstanceLedgers.Anchor],
        },
        new()
        {
            Id = "tank",
            Title = "Бак",
            BuiltIn = true,
            Reader = "tank",
            Substances = [SubstanceLedgers.Boundary],
        },
        new()
        {
            Id = "scanner",
            Title = "Сканер",
            BuiltIn = true,
            Reader = "scanner",
            Substances = [SubstanceLedgers.Signal],
        },
    ];
}
