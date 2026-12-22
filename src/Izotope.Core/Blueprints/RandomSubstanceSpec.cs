namespace Izotope.Core.Blueprints;

/// <summary>
/// Случайный выбор вещества ячейки чертежа: правило и варианты из реестра 58.
/// Не зависит от случайной массы: оба поля могут действовать одновременно.
/// </summary>
public sealed class RandomSubstanceSpec
{
    public string Rule { get; init; } = "choice";
    public IReadOnlyList<RandomSubstanceOption> Options { get; init; } = [];
}
