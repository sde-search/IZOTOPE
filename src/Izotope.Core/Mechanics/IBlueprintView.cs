namespace Izotope.Core.Mechanics;

/// <summary>Источник чертежей для механик (файл конструкторов + PostgreSQL).</summary>
public interface IBlueprintView
{
    BlueprintInfo? GetBlueprint(string blueprintId);
}

/// <summary>Пустой источник: механика работает без чертежей (юнит-тесты, превью).</summary>
public sealed class EmptyBlueprintView : IBlueprintView
{
    public static readonly EmptyBlueprintView Instance = new();

    public BlueprintInfo? GetBlueprint(string blueprintId) => null;
}
