using System.Globalization;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;

namespace Izotope.Server.Features.Mechanics.Construction;

/// <summary>Часовой тик очереди: прогресс, модификаторы и завершение заказов.</summary>
internal static class ConstructionTick
{
    public static async Task<IReadOnlyList<MechanicEffect>> AdvanceAsync(
        MechanicRuntimeContext context,
        CancellationToken ct)
    {
        var state = ConstructionStateJson.Parse(context.StateJson);
        if (state.Orders.Count == 0)
            return [];

        var settings = ConstructionSettings.From(context.Context.Parameters, context.Randomizer, context.Seed);
        var speed = MechanicChannels.EfficiencyPermille(
            context.AllCells,
            MechanicChannels.WithKey(context.AllProperties, "construction.speed"));
        var slow = MechanicChannels.EfficiencyPermille(
            context.AllCells,
            MechanicChannels.WithKey(context.AllProperties, "construction.slow"));
        var step = ConstructionMath.ProgressStep(settings.Rate, speed, slow);

        var builds = new List<MechanicEffect>();
        var events = new List<MechanicEffect>();
        var remaining = new List<ConstructionOrder>();
        var changed = false;
        (long X, long Y)? builder = null;

        foreach (var order in state.Orders)
        {
            if (!ConstructionMath.ShouldAdvance(settings.TickUnit, order.LastTickTurn, context.Turn))
            {
                remaining.Add(order);
                continue;
            }

            var progress = ConstructionStateJson.MassOf(order.Progress) + step;
            order.Progress = progress.ToString(CultureInfo.InvariantCulture);
            order.LastTickTurn = context.Turn;
            changed = true;

            if (progress < ConstructionStateJson.MassOf(order.TotalMass))
            {
                remaining.Add(order);
                continue;
            }

            var blueprint = context.Blueprints.GetBlueprint(order.BlueprintId);
            var components = ConstructionMath.ParseStored(order.Components);
            if (blueprint == null || components.Count == 0)
            {
                remaining.Add(order);
                continue;
            }

            if (order.ParentEntityId == null && builder == null)
                builder = await ReadBuilder(context, ct);
            var x = order.ParentEntityId == null ? builder!.Value.X : order.X;
            var y = order.ParentEntityId == null ? builder!.Value.Y : order.Y;

            builds.Add(new BuildEntityEffect(
                context.EntityId,
                order.BlueprintId,
                blueprint.Name,
                blueprint.Category,
                x,
                y,
                order.ParentEntityId == null ? null : new EntityId((ulong)order.ParentEntityId.Value),
                components,
                blueprint.Properties,
                blueprint.Cells));

            events.Add(new EmitEventEffect(
                ConstructionMechanic.KeyName,
                $"Постройка «{blueprint.Name}» завершена.",
                context.EntityId));
        }

        state.Orders = remaining;
        if (!changed)
            return [];

        var effects = new List<MechanicEffect>();
        effects.AddRange(builds);
        effects.Add(new SetStateEffect(
            context.EntityId,
            ConstructionMechanic.KeyName,
            ConstructionStateJson.Serialize(state)));
        effects.AddRange(events);
        return effects;
    }

    private static async Task<(long X, long Y)> ReadBuilder(
        MechanicRuntimeContext context,
        CancellationToken ct)
    {
        var builder = await context.World.GetEntityAsync(checked((long)context.EntityId.Value), ct)
            ?? throw new InvalidOperationException("Строитель не найден.");
        return (builder.X, builder.Y);
    }
}
