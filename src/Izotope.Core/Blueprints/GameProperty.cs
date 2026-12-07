namespace Izotope.Core.Blueprints;

/// <summary>
/// Игровая способность. Чертёж подключает её и задаёт свои веса.
/// Пустой Reader значит, что метод хода ещё не написан. На чертёж процесс всё равно ставится.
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

    public GameProperty WithDependencies(
        string title,
        IReadOnlyList<PropertyAxisRule> axes,
        IReadOnlyList<PropertyWeight> weights) =>
        new()
        {
            Id = Id,
            Title = string.IsNullOrWhiteSpace(title) ? Title : title.Trim(),
            Axes = axes,
            Reader = Reader,
            BuiltIn = BuiltIn,
            ReadRoles = ReadRoles,
            StarterWeights = weights,
        };
}
