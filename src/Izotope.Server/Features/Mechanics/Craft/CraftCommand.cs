using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;

namespace Izotope.Server.Features.Mechanics.Craft;

/// <summary>Команда запуска производства: снимок чертежа, escrow компонентов и состояние.</summary>
internal static class CraftCommand
{
    public static async Task<IReadOnlyList<MechanicEffect>> ExecuteAsync(
        int tier,
        string key,
        MechanicCommandContext context,
        CancellationToken ct)
    {
        var runtime = context.Runtime;
        var activeProperty = runtime.AllProperties.FirstOrDefault(property => string.Equals(
            PropertyRules.NormalizeKey(property.Reader),
            key,
            StringComparison.Ordinal));
        if (activeProperty == null)
            throw new MechanicCommandException($"У станка нет свойства механики '{key}'.");

        if (!CraftCargo.HasProperty(runtime.AllProperties, CargoCapacity.Key))
            throw new MechanicCommandException("У станка нет свойства cargo (трюм обязателен).");

        var blueprintId = Field(context, "blueprintId");
        if (blueprintId.Length == 0)
            throw new MechanicCommandException("Укажи чертёж.");

        var blueprint = context.Blueprints.GetBlueprint(blueprintId)
            ?? throw new MechanicCommandException($"Чертёж «{blueprintId}» не найден.");

        var state = CraftStateJson.Parse(runtime.StateJson);
        if (state.Order != null)
            throw new MechanicCommandException("Станок уже занят производством.");

        var settings = CraftSettings.From(tier, runtime.Context.Parameters, runtime.Randomizer, runtime.Seed);
        IReadOnlyList<BlueprintCellRef> cells;
        if (blueprint.Nodes.Count > 0)
        {
            cells = CraftMath.RollCells(
                blueprint.Nodes,
                blueprint.Id,
                runtime.EntityId.Value,
                (long)state.NextOrderNumber);
        }
        else
        {
            cells = blueprint.Cells.ToList();
        }

        if (cells.Count == 0)
            throw new MechanicCommandException("Чертёж пуст.");

        var components = BlueprintRecipeMath.RequiredComponents(cells);
        if (components.Count == 0)
            throw new MechanicCommandException("Чертёж пуст.");

        var spendErrors = BlueprintRecipeMath.ValidateSpendable(components.Keys);
        if (spendErrors.Count > 0)
            throw new MechanicCommandException(spendErrors[0]);

        var stationId = checked((long)runtime.EntityId.Value);
        var station = await runtime.World.GetEntityAsync(stationId, ct)
            ?? throw new MechanicCommandException("Станок не найден.");
        var balances = await runtime.World.GetBalancesAsync(stationId, ct);
        var free = CraftCargo.FreeCargo(
            station.TemplateName,
            runtime.AllProperties,
            balances,
            runtime.AllCells,
            runtime.Randomizer,
            runtime.Seed);

        foreach (var pair in components.OrderBy(pair => pair.Key.Value))
        {
            var have = free.GetValueOrDefault(pair.Key);
            if (have < pair.Value)
            {
                throw new MechanicCommandException(
                    $"В трюме не хватает вещества {SubstanceNames.GetName(pair.Key)}: "
                    + $"нужно {pair.Value}, есть {have}.");
            }
        }

        _ = settings;
        var order = new CraftOrder
        {
            BlueprintId = blueprint.Id,
            BlueprintName = blueprint.Name,
            Category = blueprint.Category,
            Cells = cells
                .Select(cell => new CraftOrderCell
                {
                    Id = cell.Id,
                    LedgerId = cell.LedgerId.Value,
                    Mass = cell.Mass.ToString(CultureInfo.InvariantCulture),
                })
                .ToList(),
            Properties = blueprint.Properties.ToList(),
            Components = components
                .OrderBy(pair => pair.Key.Value)
                .ToDictionary(
                    pair => pair.Key.Value.ToString(CultureInfo.InvariantCulture),
                    pair => pair.Value.ToString(CultureInfo.InvariantCulture),
                    StringComparer.Ordinal),
            TotalMass = BlueprintRecipeMath.TotalMass(components).ToString(CultureInfo.InvariantCulture),
            Progress = "0",
            LastTickTurn = -1,
        };
        state.Order = order;
        state.NextOrderNumber++;

        var transfers = components
            .OrderBy(pair => pair.Key.Value)
            .Select(pair => new TransferEffect(
                AccountId.From(runtime.EntityId, pair.Key),
                AccountId.From(SystemEntityIds.CraftEscrow, pair.Key),
                pair.Key,
                pair.Value))
            .ToList();

        return
        [
            new TransferBatchEffect(transfers),
            new SetStateEffect(runtime.EntityId, key, CraftStateJson.Serialize(state)),
            new EmitEventEffect(key, $"Производство «{blueprint.Name}» начато.", runtime.EntityId),
        ];
    }

    private static string Field(MechanicCommandContext context, string name) =>
        context.Fields.TryGetValue(name, out var value) ? value.Trim() : "";
}
