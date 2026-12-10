namespace Izotope.Core.Blueprints;

/// <summary>
/// Механика канала: код, который читает ключ свойства и получает контекст чертежа.
/// Реестр механик — подсказка конструктору; любой ключ можно сохранить без механики.
/// </summary>
public interface IGameMechanic
{
    string Key { get; }

    string Title { get; }

    string Description { get; }

    /// <summary>Схема параметров, которые автор задаёт в конструкторе.</summary>
    IReadOnlyList<MechanicParameter> Parameters { get; }

    MechanicResult Evaluate(MechanicContext context);

    /// <summary>Проверка значений параметров сверх общей схемы; по умолчанию ограничений нет.</summary>
    IReadOnlyList<string> ValidateParameters(IReadOnlyDictionary<string, string> parameters) => [];
}
