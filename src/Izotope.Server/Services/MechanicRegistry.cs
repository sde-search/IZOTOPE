using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;

namespace Izotope.Server.Services;

/// <summary>Реестр механик: поиск по ключу и описание схем для API.</summary>
public sealed class MechanicRegistry
{
    private readonly IReadOnlyList<IMechanic> _all;

    public MechanicRegistry(IEnumerable<IMechanic> mechanics)
    {
        _all = mechanics.ToList();
    }

    public IReadOnlyList<IMechanic> All => _all;

    public IMechanic? Find(string? key)
    {
        var normalized = PropertyRules.NormalizeKey(key);
        return normalized.Length == 0
            ? null
            : _all.FirstOrDefault(mechanic => string.Equals(mechanic.Key, normalized, StringComparison.Ordinal));
    }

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
            commands = mechanic is ICommandMechanic command
                ? command.CommandSchema.Select(field => new
                {
                    name = field.Name,
                    title = field.Title,
                    kind = field.Kind switch
                    {
                        CommandFieldKind.LedgerMap => "ledgerMap",
                        _ => field.Kind.ToString().ToLowerInvariant(),
                    },
                    required = field.Required,
                    description = field.Description,
                    unit = field.Unit,
                    options = field.Options,
                    optionLabels = field.OptionLabels,
                })
                : null,
            stateful = mechanic is IStatefulMechanic,
            turn = mechanic is ITurnMechanic,
        });
}
