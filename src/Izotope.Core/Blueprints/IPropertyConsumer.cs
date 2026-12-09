namespace Izotope.Core.Blueprints;

/// <summary>
/// Потребитель канала свойства: код механики, который читает ключ <see cref="Key"/>.
/// Реестр потребителей — только подсказка автору, конструктор ничего не запрещает.
/// </summary>
public interface IPropertyConsumer
{
    /// <summary>Ключ канала, на который подписан код механики (например, "speed").</summary>
    string Key { get; }

    /// <summary>Короткое имя механики для интерфейса (например, "движение").</summary>
    string Title { get; }

    /// <summary>Что именно считает механика.</summary>
    string Description { get; }

    /// <summary>
    /// Оценка канала. Ноль — механика не даёт значения; null — ключ не её.
    /// </summary>
    long? Evaluate(PropertyChannel channel);
}
