using System.Globalization;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;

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
        WorldEntityRecord? builder = null;

        foreach (var order in state.Orders)
        {
            if (context.DtSeconds != 3600)
            {
                order.ElapsedSeconds += context.DtSeconds;
                var required = string.Equals(settings.TickUnit, "day", StringComparison.Ordinal) ? 86400L : 1L;
                if (order.ElapsedSeconds < required)
                {
                    remaining.Add(order);
                    changed = true;
                    continue;
                }

                order.ElapsedSeconds = 0;
                var dtStep = ConstructionMath.ProgressStepDt(
                    settings.Rate, speed, slow,
                    string.Equals(settings.TickUnit, "day", StringComparison.Ordinal) ? 3600 : context.DtSeconds,
                    order.ProgressRemainder);
                step = string.Equals(settings.TickUnit, "day", StringComparison.Ordinal)
                    ? step
                    : dtStep.WholeDelta;
                if (!string.Equals(settings.TickUnit, "day", StringComparison.Ordinal))
                    order.ProgressRemainder = dtStep.NewRemainder;
            }
            else if (!ConstructionMath.ShouldAdvance(settings.TickUnit, order.LastTickTurn, context.Turn))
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

            if (builder == null)
                builder = await context.World.GetEntityAsync(checked((long)context.EntityId.Value), ct)
                    ?? throw new InvalidOperationException("Строитель не найден.");
            // Наземная постройка следует за планетой: берём её актуальные координаты,
            // а не точка на момент постановки заказа.
            var parent = order.ParentEntityId is { } parentId
                ? await context.World.GetEntityAsync(parentId, ct)
                : null;
            var x = order.ParentEntityId == null ? builder.X : parent?.X ?? order.X;
            var y = order.ParentEntityId == null ? builder.Y : parent?.Y ?? order.Y;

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
                blueprint.Cells,
                builder.ControllerPlayerId is long controller && controller > 0
                    ? (ulong)controller
                    : null));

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
}
