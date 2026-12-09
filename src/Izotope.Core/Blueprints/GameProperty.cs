using Izotope.Core.Constants;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Игровая способность. Задаётся списком веществ: ячейки чертежа с этими веществами её кормят.
/// Пустой Reader значит, что метод хода ещё не написан. Число показывается, мир не двигается.
/// </summary>
public sealed class GameProperty
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public IReadOnlyList<LedgerId> Substances { get; init; } = [];
    public string Reader { get; init; } = "";
    public bool BuiltIn { get; init; }

    public bool IsDraft => string.IsNullOrWhiteSpace(Reader);

    public GameProperty WithSubstances(string title, IReadOnlyList<LedgerId> substances) =>
        new()
        {
            Id = Id,
            Title = string.IsNullOrWhiteSpace(title) ? Title : title.Trim(),
            Substances = substances,
            Reader = Reader,
            BuiltIn = BuiltIn,
        };
}
