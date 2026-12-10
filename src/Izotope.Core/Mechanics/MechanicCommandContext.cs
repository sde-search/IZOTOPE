using Izotope.Core.Blueprints;
using Izotope.Core.Constants;

namespace Izotope.Core.Mechanics;

/// <summary>Контекст команды игрока.</summary>
public sealed class MechanicCommandContext
{
    public required MechanicRuntimeContext Runtime { get; init; }
    public required EntityId Actor { get; init; }

    /// <summary>Корабль игрока — источник компонентов, если строитель другой.</summary>
    public EntityId SourceEntity { get; init; }

    public IReadOnlyDictionary<string, string> Fields { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    public IReadOnlyList<GameProperty> AllProperties => Runtime.AllProperties;
    public IReadOnlyList<MaterialFill> AllCells => Runtime.AllCells;
    public IBlueprintView Blueprints => Runtime.Blueprints;
    public IRandomizer Randomizer => Runtime.Randomizer;
    public ulong Seed => Runtime.Seed;
}
