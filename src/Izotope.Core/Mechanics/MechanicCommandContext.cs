using Izotope.Core.Constants;

namespace Izotope.Core.Mechanics;

/// <summary>Контекст команды игрока.</summary>
public sealed class MechanicCommandContext
{
    public required MechanicRuntimeContext Runtime { get; init; }
    public required EntityId Actor { get; init; }
    public IReadOnlyDictionary<string, string> Fields { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);
}
