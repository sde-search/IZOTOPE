using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Server.Services;

namespace Izotope.Server.Features.Mechanics.Construction;

/// <summary>Команда постановки заказа: проверки, перевод компонентов, состояние и событие.</summary>
internal static class ConstructionCommand
{
    public static async Task<IReadOnlyList<MechanicEffect>> ExecuteAsync(
        MechanicCommandContext context,
        CancellationToken ct)
    {
        var runtime = context.Runtime;
        var settings = ConstructionSettings.From(runtime.Context.Parameters, runtime.Randomizer, runtime.Seed);
        var builder = await runtime.World.GetEntityAsync(checked((long)runtime.EntityId.Value), ct)
            ?? throw new MechanicCommandException("Строитель не найден.");

        var blueprintId = Field(context, "blueprintId");
        var blueprint = context.Blueprints.GetBlueprint(blueprintId)
            ?? throw new MechanicCommandException($"Чертёж «{blueprintId}» не найден.");
        var allowed = ConstructionMath.AllowedCategories(settings.Domain);
        if (!allowed.Contains(blueprint.Category, StringComparer.Ordinal))
        {
            throw new MechanicCommandException(
                $"Домен {settings.Domain} строит категории: {string.Join(", ", allowed)}, "
                + $"а чертёж — {blueprint.Category}.");
        }

        if (!ConstructionMath.TryParseComponents(Field(context, "components"), out var components))
            throw new MechanicCommandException("Компоненты: ожидается объект «LedgerId → количество».");
        var mismatches = ConstructionMath.ValidateMinimum(
            ConstructionMath.ExpectedComponents(blueprint), components);
        if (mismatches.Count > 0)
            throw new MechanicCommandException(mismatches[0]);

        var state = ConstructionStateJson.Parse(runtime.StateJson);
        if (state.Orders.Count >= settings.Queue)
            throw new MechanicCommandException($"Очередь переполнена: максимум {settings.Queue}.");

        WorldEntityRecord? planet = null;
        if (string.Equals(settings.Domain, "ground", StringComparison.Ordinal))
        {
            if (!EntityId.TryParse(Field(context, "targetEntityId"), out var parsed) || parsed.Value == 0)
                throw new MechanicCommandException("Для ground-постройки нужна площадка (targetEntityId).");

            planet = await runtime.World.GetEntityAsync(checked((long)parsed.Value), ct)
                ?? throw new MechanicCommandException("Площадка не найдена.");
            if (!WithinRadius(builder, planet, settings.Radius))
                throw new MechanicCommandException("Площадка за пределами радиуса строителя.");
        }

        var payer = context.SourceEntity.Value != 0 && context.SourceEntity != runtime.EntityId
            ? context.SourceEntity
            : runtime.EntityId;
        var balances = await runtime.World.GetBalancesAsync(checked((long)payer.Value), ct);
        var installed = new Dictionary<LedgerId, UInt128>();
        if (payer == runtime.EntityId)
        {
            AddInstalled(installed, runtime.AllCells);
        }
        else
        {
            var payerEntity = await runtime.World.GetEntityAsync(checked((long)payer.Value), ct);
            if (payerEntity != null)
                AddInstalled(installed, MechanicContextBuilder.ReadMaterials(payerEntity.SlotsJson));
        }

        foreach (var (ledger, amount) in components)
        {
            var substance = new LedgerId(ledger);
            var have = CargoLedger.Free(
                balances.GetValueOrDefault(substance),
                installed.GetValueOrDefault(substance));
            if (have < amount)
            {
                throw new MechanicCommandException(
                    $"Не хватает вещества {SubstanceNames.GetName(substance)}: "
                    + $"нужно {amount}, есть {have}.");
            }
        }

        var order = new ConstructionOrder
        {
            Id = "c" + state.NextId++,
            BlueprintId = blueprint.Id,
            Components = ConstructionMath.Format(components),
            TotalMass = ConstructionMath.Total(components).ToString(CultureInfo.InvariantCulture),
            Progress = "0",
            TargetEntityId = planet?.Id.ToString(CultureInfo.InvariantCulture),
            X = planet?.X ?? builder.X,
            Y = planet?.Y ?? builder.Y,
            ParentEntityId = planet?.Id,
            LastTickTurn = -1,
        };
        state.Orders.Add(order);

        var effects = new List<MechanicEffect>();
        if (context.SourceEntity.Value != 0 && context.SourceEntity != runtime.EntityId)
        {
            foreach (var (ledger, mass) in components.OrderBy(pair => pair.Key))
            {
                effects.Add(new TransferEffect(
                    AccountId.From(context.SourceEntity, new LedgerId(ledger)),
                    AccountId.From(runtime.EntityId, new LedgerId(ledger)),
                    new LedgerId(ledger),
                    mass));
            }
        }

        effects.Add(new SetStateEffect(runtime.EntityId, ConstructionMechanic.KeyName, ConstructionStateJson.Serialize(state)));
        effects.Add(new EmitEventEffect(
            ConstructionMechanic.KeyName,
            $"Заказ на постройку «{blueprint.Name}» принят.",
            runtime.EntityId));
        return effects;
    }

    private static string Field(MechanicCommandContext context, string name) =>
        context.Fields.TryGetValue(name, out var value) ? value.Trim() : "";

    private static void AddInstalled(
        Dictionary<LedgerId, UInt128> installed,
        IReadOnlyList<MaterialFill> cells)
    {
        foreach (var cell in cells)
            installed[cell.LedgerId] = installed.GetValueOrDefault(cell.LedgerId) + cell.Mass;
    }

    private static bool WithinRadius(Izotope.Core.Storage.WorldEntityRecord builder, WorldEntityRecord target, long radius)
    {
        var dx = (Int128)builder.X - target.X;
        var dy = (Int128)builder.Y - target.Y;
        return dx * dx + dy * dy <= (Int128)radius * radius;
    }
}
