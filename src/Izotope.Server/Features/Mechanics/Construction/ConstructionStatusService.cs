using System.Globalization;
using Izotope.Core.Mechanics;

namespace Izotope.Server.Features.Mechanics.Construction;

/// <summary>Собирает очередь заказов строителя для UI/Unity.</summary>
public static class ConstructionStatusService
{
    public static ConstructionStatusResponse Build(
        long entityId,
        ConstructionState state,
        IBlueprintView blueprints,
        int queueMax,
        string tickUnit,
        UInt128 step)
    {
        var orders = state.Orders.Select(order =>
        {
            var total = ConstructionStateJson.MassOf(order.TotalMass);
            var progress = ConstructionStateJson.MassOf(order.Progress);
            var remaining = progress >= total ? UInt128.Zero : total - progress;
            string remainingTicks;
            if (remaining == UInt128.Zero)
                remainingTicks = "0";
            else if (step == UInt128.Zero)
                remainingTicks = "";
            else
                remainingTicks = (remaining / step
                    + (remaining % step == UInt128.Zero ? UInt128.Zero : UInt128.One))
                    .ToString(CultureInfo.InvariantCulture);
            return new ConstructionStatusOrder
            {
                Id = order.Id,
                BlueprintId = order.BlueprintId,
                Name = blueprints.GetBlueprint(order.BlueprintId)?.Name ?? order.BlueprintId,
                Progress = progress.ToString(CultureInfo.InvariantCulture),
                TotalMass = total.ToString(CultureInfo.InvariantCulture),
                RemainingMass = remaining.ToString(CultureInfo.InvariantCulture),
                RemainingTicks = remainingTicks,
                TargetEntityId = order.TargetEntityId,
            };
        }).ToList();

        return new ConstructionStatusResponse
        {
            EntityId = entityId.ToString(CultureInfo.InvariantCulture),
            Orders = orders,
            Queue = new ConstructionQueueInfo { Used = orders.Count, Max = queueMax },
            TickUnit = tickUnit,
        };
    }
}
