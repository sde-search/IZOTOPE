using Izotope.Core.Constants;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Свойство-канал: название, вещества и свободный ключ потребителя.
/// Ячейки чертежа, содержащие вещества, кормят канал; пустой ключ — черновик без механики.
/// </summary>
public sealed class GameProperty
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public IReadOnlyList<LedgerId> Substances { get; init; } = [];

    /// <summary>Ключ канала: свободная строка или пусто. По нему подписывается код механики.</summary>
    public string Reader { get; init; } = "";

    public bool IsDraft => string.IsNullOrWhiteSpace(Reader);

    public GameProperty With(string title, IReadOnlyList<LedgerId> substances, string reader) =>
        new()
        {
            Id = Id,
            Title = string.IsNullOrWhiteSpace(title) ? Title : title.Trim(),
            Substances = substances,
            Reader = PropertyRules.NormalizeKey(reader),
        };
}
