using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Server.Features.Mechanics.Construction;

namespace Izotope.Server.Tests;

public class ConstructionPlanTests
{
    private static readonly BlueprintInfo BaseBlueprint = new()
    {
        Id = "bp_base",
        Name = "База",
        Category = "Base",
        Cells = [new BlueprintCellRef(1, new LedgerId(316), new UInt128(0, 250))],
        Properties = [],
    };

    [Fact]
    public void Plan_shows_minimum_available_and_ticks()
    {
        var plan = Build(
            balances: new Dictionary<LedgerId, UInt128>
            {
                [new LedgerId(316)] = new UInt128(0, 469_000),
            });

        Assert.True(plan.CanBuild);
        Assert.Empty(plan.Reasons);
        Assert.Equal("250", plan.TotalMinMass);
        Assert.Equal(3, plan.EstimatedTicks);
        var item = Assert.Single(plan.Required);
        Assert.Equal(316u, item.LedgerId);
        Assert.Equal("250", item.MinMass);
        Assert.Equal("469000", item.Available);
        Assert.True(item.Enough);
    }

    [Fact]
    public void Plan_reports_shortage()
    {
        var plan = Build(balances: new Dictionary<LedgerId, UInt128>
        {
            [new LedgerId(316)] = new UInt128(0, 10),
        });

        Assert.False(plan.CanBuild);
        Assert.Contains(plan.Reasons, reason => reason.Contains("нужно минимум 250", StringComparison.Ordinal));
        Assert.False(plan.Required[0].Enough);
    }

    [Fact]
    public void Plan_reports_full_queue_and_wrong_domain()
    {
        var plan = Build(
            balances: new Dictionary<LedgerId, UInt128>(),
            domain: "ground",
            queueUsed: 3,
            blueprint: new BlueprintInfo
            {
                Id = "bp_ship",
                Name = "Корабль",
                Category = "Ship",
                Cells = [new BlueprintCellRef(1, new LedgerId(316), new UInt128(0, 1))],
            });

        Assert.False(plan.CanBuild);
        Assert.Contains(plan.Reasons, reason => reason.Contains("Очередь заполнена", StringComparison.Ordinal));
        Assert.Contains(plan.Reasons, reason => reason.Contains("категории", StringComparison.Ordinal));
    }

    [Fact]
    public void Status_maps_orders_and_remaining_mass()
    {
        var state = new ConstructionState();
        state.Orders.Add(new ConstructionOrder
        {
            Id = "c1",
            BlueprintId = "bp_base",
            TotalMass = "1000",
            Progress = "250",
            TargetEntityId = "30",
        });

        var status = ConstructionStatusService.Build(
            10,
            state,
            new FakeBlueprints(BaseBlueprint),
            3,
            "hour",
            100);

        var order = Assert.Single(status.Orders);
        Assert.Equal("База", order.Name);
        Assert.Equal("250", order.Progress);
        Assert.Equal("750", order.RemainingMass);
        Assert.Equal("8", order.RemainingTicks);
        Assert.Equal("30", order.TargetEntityId);
        Assert.Equal("hour", status.TickUnit);
        Assert.Equal(1, status.Queue.Used);
    }

    [Fact]
    public void Status_with_zero_step_leaves_remaining_ticks_blank()
    {
        var state = new ConstructionState();
        state.Orders.Add(new ConstructionOrder
        {
            Id = "c1",
            BlueprintId = "bp_base",
            TotalMass = "1000",
            Progress = "250",
        });

        var status = ConstructionStatusService.Build(
            10,
            state,
            new FakeBlueprints(BaseBlueprint),
            3,
            "hour",
            UInt128.Zero);

        var order = Assert.Single(status.Orders);
        Assert.Equal("", order.RemainingTicks);
        Assert.Equal("750", order.RemainingMass);
    }

    private static ConstructionPlanResponse Build(
        IReadOnlyDictionary<LedgerId, UInt128> balances,
        string domain = "space",
        int queueUsed = 0,
        BlueprintInfo? blueprint = null)
    {
        blueprint ??= BaseBlueprint;
        return ConstructionPlanService.Build(
            10,
            blueprint,
            new ConstructionSettings(domain, "hour", 100, 3, 5000),
            ConstructionMath.ExpectedComponents(blueprint),
            balances,
            queueUsed);
    }

    private sealed class FakeBlueprints : Izotope.Core.Mechanics.IBlueprintView
    {
        private readonly BlueprintInfo _blueprint;

        public FakeBlueprints(BlueprintInfo blueprint)
        {
            _blueprint = blueprint;
        }

        public BlueprintInfo? GetBlueprint(string blueprintId) =>
            blueprintId == _blueprint.Id ? _blueprint : null;
    }
}
