using Izotope.Core.Constants;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Свойство-канал: название, вещества, свободный ключ механики и её параметры.
/// Ячейки чертежа, содержащие вещества, кормят канал; пустой ключ — черновик.
/// </summary>
public sealed class GameProperty
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public IReadOnlyList<LedgerId> Substances { get; init; } = [];

    /// <summary>Ключ канала: свободная строка или пусто. По нему подписывается код механики.</summary>
    public string Reader { get; init; } = "";

    /// <summary>Параметры механики, заданные автором (имя → строка).</summary>
    public IReadOnlyDictionary<string, string> Parameters { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Описание механики (напоминание автору, 0–1000 символов).</summary>
    public string Description { get; init; } = "";

    /// <summary>Признак «Доступно для ИИ»: свойство можно использовать в программе механики ai.</summary>
    public bool Automatable { get; init; }

    public bool IsDraft => string.IsNullOrWhiteSpace(Reader);

    public GameProperty With(
        string title,
        IReadOnlyList<LedgerId> substances,
        string reader,
        IReadOnlyDictionary<string, string>? parameters = null,
        string? description = null,
        bool? automatable = null) =>
        new()
        {
            Id = Id,
            Title = string.IsNullOrWhiteSpace(title) ? Title : title.Trim(),
            Substances = substances,
            Reader = PropertyRules.NormalizeKey(reader),
            Parameters = parameters ?? Parameters,
            Description = description ?? Description,
            Automatable = automatable ?? Automatable,
        };
}
