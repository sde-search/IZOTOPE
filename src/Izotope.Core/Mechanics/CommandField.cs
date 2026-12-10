namespace Izotope.Core.Mechanics;

/// <summary>Описание поля команды для общей формы и серверной валидации.</summary>
public sealed class CommandField
{
    public required string Name { get; init; }
    public required string Title { get; init; }
    public CommandFieldKind Kind { get; init; } = CommandFieldKind.Text;
    public bool Required { get; init; }
    public string Description { get; init; } = "";

    /// <summary>Допустимые значения для <see cref="CommandFieldKind.Select"/>.</summary>
    public IReadOnlyList<string> Options { get; init; } = [];

    /// <summary>Человеческие подписи для Options.</summary>
    public IReadOnlyList<string> OptionLabels { get; init; } = [];

    /// <summary>Единица измерения для Number/LedgerMap.</summary>
    public string Unit { get; init; } = "";
}
