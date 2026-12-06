namespace Izotope.Core.Blueprints;

/// <summary>
/// Результат валидации рекурсивного дерева слотов чертежа.
/// </summary>
public sealed class BlueprintValidationResult
{
    public IReadOnlyList<string> Errors { get; }
    public bool IsValid => Errors.Count == 0;

    public BlueprintValidationResult(IReadOnlyList<string> errors)
    {
        Errors = errors;
    }
}
