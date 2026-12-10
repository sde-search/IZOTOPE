using System.Globalization;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;

namespace Izotope.Server.Features.Mechanics.Construction;

/// <summary>Собирает план стройки: минимумы, наличие, очередь и причины отказа.</summary>
public static class ConstructionPlanService
{
    public static ConstructionPlanResponse Build(
        long entityId,
        BlueprintInfo blueprint,
        ConstructionSettings settings,
        IReadOnlyDictionary<uint, UInt128> expected,
        IReadOnlyDictionary<LedgerId, UInt128> balances,
        int queueUsed)
    {
        var required = new List<ConstructionPlanItem>(expected.Count);
        var reasons = new List<string>();
        var totalMin = UInt128.Zero;
        foreach (var (ledger, minMass) in expected.OrderBy(pair => pair.Key))
        {
            var substance = new LedgerId(ledger);
            var available = balances.GetValueOrDefault(substance);
            var enough = available >= minMass;
            totalMin += minMass;
            required.Add(new ConstructionPlanItem
            {
                LedgerId = ledger,
                Name = SubstanceNames.GetName(substance),
                MinMass = minMass.ToString(CultureInfo.InvariantCulture),
                Available = available.ToString(CultureInfo.InvariantCulture),
                Enough = enough,
            });
            if (!enough)
            {
                reasons.Add(
                    $"Не хватает вещества {SubstanceNames.GetName(substance)}: "
                    + $"нужно минимум {minMass}, есть {available}.");
            }
        }

        var allowed = ConstructionMath.AllowedCategories(settings.Domain);
        if (!allowed.Contains(blueprint.Category, StringComparer.Ordinal))
        {
            reasons.Add(
                $"Домен {settings.Domain} строит категории: {string.Join(", ", allowed)}, "
                + $"а чертёж — {blueprint.Category}.");
        }

        if (queueUsed >= settings.Queue)
            reasons.Add($"Очередь заполнена: {queueUsed} из {settings.Queue}.");

        var ticks = settings.Rate <= 0 || totalMin == UInt128.Zero
            ? 0
            : (long)((totalMin + (UInt128)settings.Rate - 1) / (UInt128)settings.Rate);

        return new ConstructionPlanResponse
        {
            EntityId = entityId.ToString(CultureInfo.InvariantCulture),
            BlueprintId = blueprint.Id,
            BlueprintName = blueprint.Name,
            Category = blueprint.Category,
            Domain = settings.Domain,
            Required = required,
            TotalMinMass = totalMin.ToString(CultureInfo.InvariantCulture),
            Queue = new ConstructionQueueInfo { Used = queueUsed, Max = checked((int)settings.Queue) },
            Rate = settings.Rate,
            Radius = settings.Radius,
            TickUnit = settings.TickUnit,
            EstimatedTicks = ticks,
            CanBuild = reasons.Count == 0,
            Reasons = reasons,
        };
    }
}
