using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;

namespace Izotope.Server.Features.Mechanics.Cargo;

/// <summary>Трюм: ёмкость из свойства и команды put/take одним переводом.</summary>
public sealed class CargoMechanic : ICommandMechanic, IAsyncCommandMechanic
{
    public const string KeyName = "cargo";

    public string Key => KeyName;
    public string Title => "Трюм";
    public string Description => "Ёмкость трюма и команды положить/взять.";
    public IReadOnlyList<MechanicParameter> Parameters { get; } =
    [
        new()
        {
            Name = "capacity",
            Title = "Ёмкость",
            Kind = MechanicParameterKind.Number,
            DefaultValue = "1000",
            Unit = "квант",
            Description = "Сколько массы помещается в трюм, кванты.",
        },
    ];

    public IReadOnlyList<CommandField> CommandSchema { get; } =
    [
        new()
        {
            Name = "action",
            Title = "Действие",
            Kind = CommandFieldKind.Select,
            Required = true,
            Options = ["put", "take"],
            OptionLabels = ["Положить", "Взять"],
            Description = "put — положить груз в трюм; take — забрать груз из трюма.",
        },
        new()
        {
            Name = "substance",
            Title = "Вещество",
            Kind = CommandFieldKind.Ledger,
            Required = true,
            Description = "Какое вещество перемещаем.",
        },
        new()
        {
            Name = "amount",
            Title = "Количество",
            Kind = CommandFieldKind.Number,
            Required = true,
            Unit = "квант",
            Description = "Сколько квантов перемещаем; больше нуля.",
        },
    ];

    public MechanicResult Evaluate(MechanicContext context) =>
        MechanicResult.Number(
            (long)CargoCapacity.CapacityFromParameters(
                context.Parameters, context.Randomizer, context.Seed),
            "квант");

    public IReadOnlyList<MechanicEffect> Execute(MechanicCommandContext context) => [];

    public async Task<IReadOnlyList<MechanicEffect>> ExecuteAsync(
        MechanicCommandContext context,
        CancellationToken ct = default)
    {
        var runtime = context.Runtime;
        if (!runtime.AllProperties.Any(property => string.Equals(
                PropertyRules.NormalizeKey(property.Reader),
                KeyName,
                StringComparison.Ordinal)))
            throw new MechanicCommandException("У сущности нет свойства cargo.");

        var action = Field(context, "action");
        if (action is not ("put" or "take"))
            throw new MechanicCommandException("action: ожидается put или take.");

        if (!uint.TryParse(Field(context, "substance"), out var ledgerId)
            || !SubstanceLedgers.AllSubstances.Any(id => id.Value == ledgerId))
            throw new MechanicCommandException("substance: неизвестный LedgerId.");

        if (!UInt128.TryParse(Field(context, "amount"), out var amount) || amount == UInt128.Zero)
            throw new MechanicCommandException("amount: нужно положительное целое.");

        var target = runtime.EntityId;
        var source = context.SourceEntity;
        if (source.Value == 0)
            throw new MechanicCommandException("Не указан корабль игрока.");
        if (source == target)
            throw new MechanicCommandException("Источник и цель совпадают.");

        var balances = await runtime.World.GetBalancesAsync(
            checked((long)target.Value), ct);
        var installed = new Dictionary<LedgerId, UInt128>();
        foreach (var cell in runtime.AllCells)
            installed[cell.LedgerId] = installed.GetValueOrDefault(cell.LedgerId) + cell.Mass;

        var stacks = CargoBook.Stacks(balances, installed, UInt128.Zero);
        var capacity = CargoCapacity.CapacityFromParameters(
            runtime.Context.Parameters, runtime.Randomizer, runtime.Seed);
        var substance = new LedgerId(ledgerId);

        if (action == "put")
        {
            var used = CargoBook.Used(stacks);
            if (used + amount > capacity)
                throw new MechanicCommandException(
                    $"Трюм переполнится: занято {used}, ёмкость {capacity}.");
            return [Transfer(source, target, substance, amount)];
        }

        var free = stacks
            .Where(stack => stack.Ledger == substance)
            .Aggregate(UInt128.Zero, (sum, stack) => sum + stack.Amount);
        if (free < amount)
            throw new MechanicCommandException(
                $"В трюме «{SubstanceNames.GetName(substance)}»: {free}, нужно {amount}.");

        return [Transfer(target, source, substance, amount)];
    }

    private static TransferEffect Transfer(
        EntityId from,
        EntityId to,
        LedgerId substance,
        UInt128 amount) =>
        new(
            AccountId.From(from, substance),
            AccountId.From(to, substance),
            substance,
            amount);

    private static string Field(MechanicCommandContext context, string name) =>
        context.Fields.TryGetValue(name, out var value) ? value.Trim() : "";
}
