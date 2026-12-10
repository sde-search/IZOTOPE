using Izotope.Core.Blueprints;

namespace Izotope.Server.Services;

/// <summary>
/// Реестр реализованных механик. Только подсказка: конструктор принимает любой ключ,
/// а оценку получают лишь известные механики.
/// </summary>
public sealed class PropertyMechanics
{
    private readonly IReadOnlyList<IGameMechanic> _all;

    public PropertyMechanics(IEnumerable<IGameMechanic> mechanics)
    {
        _all = mechanics.ToList();
    }

    public IReadOnlyList<IGameMechanic> All => _all;

    public IGameMechanic? Find(string? key)
    {
        var normalized = PropertyRules.NormalizeKey(key);
        return normalized.Length == 0
            ? null
            : _all.FirstOrDefault(mechanic => string.Equals(mechanic.Key, normalized, StringComparison.Ordinal));
    }

    /// <summary>Результат механики или null, если ключ не реализован.</summary>
    public MechanicResult? Evaluate(string? key, MechanicContext context) => Find(key)?.Evaluate(context);

    /// <summary>Схема для конструктора: ключ, название, описание и параметры.</summary>
    public IEnumerable<object> Describe() =>
        _all.Select(mechanic => new
        {
            key = mechanic.Key,
            title = mechanic.Title,
            description = mechanic.Description,
            parameters = mechanic.Parameters.Select(parameter => new
            {
                name = parameter.Name,
                title = parameter.Title,
                kind = parameter.Kind == MechanicParameterKind.Number ? "number" : "text",
                defaultValue = parameter.DefaultValue,
                description = parameter.Description,
            }),
        });
}
