using Izotope.Core.Blueprints;

namespace Izotope.Server.Services;

/// <summary>
/// Реестр реализованных потребителей каналов. Только подсказка: конструктор
/// принимает любой ключ, а оценку получают лишь известные механики.
/// </summary>
public sealed class PropertyConsumers
{
    private readonly IReadOnlyList<IPropertyConsumer> _all;

    public PropertyConsumers(IEnumerable<IPropertyConsumer> consumers)
    {
        _all = consumers.ToList();
    }

    public IReadOnlyList<IPropertyConsumer> All => _all;

    public IPropertyConsumer? Find(string? key)
    {
        var normalized = PropertyRules.NormalizeKey(key);
        return normalized.Length == 0
            ? null
            : _all.FirstOrDefault(consumer => string.Equals(consumer.Key, normalized, StringComparison.Ordinal));
    }

    /// <summary>Оценка канала известным потребителем; null — механики ещё нет.</summary>
    public long? Evaluate(string? key, PropertyChannel channel) => Find(key)?.Evaluate(channel);
}

