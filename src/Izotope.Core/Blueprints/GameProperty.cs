namespace Izotope.Core.Blueprints;

/// <summary>
/// Игровая способность. Чертёж подключает её и задаёт свои веса.
/// Пустой Reader — черновик: на объект не вешается.
/// </summary>
public sealed class GameProperty
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required IReadOnlyList<PropertyAxisRule> Axes { get; init; }
    public string Reader { get; init; } = "";
    public bool BuiltIn { get; init; }
    public IReadOnlyList<string> ReadRoles { get; init; } = [];
    public IReadOnlyList<PropertyWeight> StarterWeights { get; init; } = [];

    public bool IsDraft => string.IsNullOrWhiteSpace(Reader);
}
