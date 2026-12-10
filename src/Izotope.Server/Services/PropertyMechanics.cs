using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;

namespace Izotope.Server.Services;

/// <summary>
/// Обёртка превью над <see cref="MechanicRegistry"/>: конструктор принимает любой ключ,
/// а оценку получают лишь известные механики.
/// </summary>
public sealed class PropertyMechanics
{
    private readonly MechanicRegistry _registry;

    public PropertyMechanics(MechanicRegistry registry)
    {
        _registry = registry;
    }

    public IReadOnlyList<IMechanic> All => _registry.All;

    public IMechanic? Find(string? key) => _registry.Find(key);

    /// <summary>Результат механики или null, если ключ не реализован.</summary>
    public MechanicResult? Evaluate(string? key, MechanicContext context) => Find(key)?.Evaluate(context);

    /// <summary>Схема для конструктора: ключ, название, описание и параметры.</summary>
    public IEnumerable<object> Describe() =>
        _registry.All.Select(mechanic => new
        {
            key = mechanic.Key,
            title = mechanic.Title,
            description = mechanic.Description,
            parameters = mechanic.Parameters.Select(parameter => new
            {
                name = parameter.Name,
                title = parameter.Title,
                kind = parameter.Kind switch
                {
                    MechanicParameterKind.Number => "number",
                    MechanicParameterKind.Select => "select",
                    MechanicParameterKind.Ledger => "ledger",
                    _ => "text",
                },
                defaultValue = parameter.DefaultValue,
                description = parameter.Description,
                unit = parameter.Unit,
                options = parameter.Options,
                optionLabels = parameter.OptionLabels,
            }),
        });
}
