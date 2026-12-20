using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Server.Features.Mechanics.Tank;

namespace Izotope.Core.Tests;

public class FuelTankPumpTests
{
    [Fact]
    public void To_tank_moves_fill_and_keeps_free_protium_sum()
    {
        Assert.True(FuelTankPump.TryApply(
            FuelTankPump.ToTank, 100, fill: 10, cargoProtium: 500,
            tankCapacity: 1000, cargoUsed: 500, cargoCapacity: 2000,
            out var next, out var error));
        Assert.Equal("", error);
        Assert.Equal(new UInt128(0, 110), next);
        Assert.Equal(new UInt128(0, 510), next + 400);
    }

    [Fact]
    public void To_cargo_rejects_when_hold_is_full()
    {
        Assert.False(FuelTankPump.TryApply(
            FuelTankPump.ToCargo, 50, fill: 200, cargoProtium: 0,
            tankCapacity: 1000, cargoUsed: 1000, cargoCapacity: 1000,
            out _, out var error));
        Assert.Contains("Трюм не вместит", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Pump_does_not_change_ledger_balances()
    {
        var balances = new Dictionary<LedgerId, UInt128>
        {
            [SubstanceLedgers.Protium] = 5000,
        };
        var installed = new Dictionary<LedgerId, UInt128>
        {
            [SubstanceLedgers.Protium] = 1000,
        };
        var fill = FuelTankFill.Resolve("""{"fuel.tank":{"fill":"500"}}""", 4000, 2000);
        var cargo = FuelTankFill.CargoProtium(4000, fill);
        Assert.True(FuelTankPump.TryApply(
            FuelTankPump.ToTank, 200, fill, cargo, 2000, cargo, 10_000,
            out var next, out _));
        Assert.Equal(new UInt128(0, 5000),
            installed[SubstanceLedgers.Protium]
            + next
            + FuelTankFill.CargoProtium(4000, next));
        Assert.Equal(new UInt128(0, 5000), balances[SubstanceLedgers.Protium]);
    }

    [Fact]
    public async Task Command_writes_fuel_tank_state_without_transfer()
    {
        var mechanic = new TankMechanic();
        var effects = await mechanic.ExecuteAsync(Command(
            fill: 10, freeProtium: 110, tank: 1000, cargo: 5000, direction: FuelTankPump.ToTank, amount: "50"));

        var state = Assert.IsType<SetStateEffect>(Assert.Single(effects));
        Assert.Equal(FuelTankFill.StateKey, state.MechanicKey);
        Assert.Equal(new FuelTankFill(60).ToJson(), state.Json);
        Assert.Empty(effects.OfType<TransferEffect>());
    }

    [Fact]
    public async Task Command_rejects_more_than_cargo_protium()
    {
        var mechanic = new TankMechanic();
        var error = await Assert.ThrowsAsync<MechanicCommandException>(() =>
            mechanic.ExecuteAsync(Command(
                fill: 10, freeProtium: 20, tank: 1000, cargo: 5000, direction: FuelTankPump.ToTank, amount: "50")));
        Assert.Contains("трюме", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void To_tank_rejects_when_tank_overflows()
    {
        Assert.False(FuelTankPump.TryApply(
            FuelTankPump.ToTank, 100, fill: 950, cargoProtium: 500,
            tankCapacity: 1000, cargoUsed: 0, cargoCapacity: 2000,
            out _, out var error));
        Assert.Contains("Бак переполнится", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Command_moves_tank_to_cargo()
    {
        var mechanic = new TankMechanic();
        var effects = await mechanic.ExecuteAsync(Command(
            fill: 100, freeProtium: 500, tank: 1000, cargo: 5000,
            direction: FuelTankPump.ToCargo, amount: "40"));
        var state = Assert.IsType<SetStateEffect>(Assert.Single(effects));
        Assert.Equal(new FuelTankFill(60).ToJson(), state.Json);
    }

    [Fact]
    public async Task Command_rejects_zero_amount()
    {
        var mechanic = new TankMechanic();
        var error = await Assert.ThrowsAsync<MechanicCommandException>(() =>
            mechanic.ExecuteAsync(Command(
                fill: 100, freeProtium: 500, tank: 1000, cargo: 5000,
                direction: FuelTankPump.ToTank, amount: "0")));
        Assert.Contains("amount", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Command_rejects_cargo_overflow()
    {
        var mechanic = new TankMechanic();
        var error = await Assert.ThrowsAsync<MechanicCommandException>(() =>
            mechanic.ExecuteAsync(Command(
                fill: 100, freeProtium: 200, tank: 1000, cargo: 100,
                direction: FuelTankPump.ToCargo, amount: "50")));
        Assert.Contains("Трюм не вместит", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Command_rejects_missing_tank_property()
    {
        var mechanic = new TankMechanic();
        var error = await Assert.ThrowsAsync<MechanicCommandException>(() =>
            mechanic.ExecuteAsync(Command(
                fill: 10, freeProtium: 110, tank: 1000, cargo: 5000,
                direction: FuelTankPump.ToCargo, amount: "5", withTank: false)));
        Assert.Contains("tank", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static MechanicCommandContext Command(
        UInt128 fill,
        UInt128 freeProtium,
        UInt128 tank,
        UInt128 cargo,
        string direction,
        string amount,
        bool withTank = true)
    {
        var tankProp = new GameProperty
        {
            Id = "prop_tank",
            Title = "БАК",
            Reader = TankCapacity.Key,
            Substances = [SubstanceLedgers.Protium],
            Parameters = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["capacity"] = tank.ToString(),
            },
        };
        var cargoProp = new GameProperty
        {
            Id = "prop_cargo",
            Title = "ТРЮМ",
            Reader = CargoCapacity.Key,
            Substances = [SubstanceLedgers.Protium],
            Parameters = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["capacity"] = cargo.ToString(),
            },
        };
        var properties = withTank
            ? new GameProperty[] { tankProp, cargoProp }
            : [cargoProp];
        var installed = UInt128.Zero;
        var balance = installed + freeProtium;
        var state = "{\"fuel.tank\":" + new FuelTankFill(fill).ToJson() + "}";
        var runtime = new MechanicRuntimeContext
        {
            Context = new MechanicContext
            {
                Cells = [],
                TotalMass = UInt128.Zero,
                Properties = properties,
                Parameters = tankProp.Parameters,
                Traits = MaterialTraitRegistry.Default,
            },
            EntityId = new EntityId(10),
            StateJson = "{}",
            Turn = 1,
            World = new FakeWorld(
                new Dictionary<LedgerId, UInt128> { [SubstanceLedgers.Protium] = balance },
                state),
            AllProperties = properties,
            AllCells = [],
        };
        return new MechanicCommandContext
        {
            Runtime = runtime,
            Actor = new EntityId(1001),
            SourceEntity = new EntityId(10),
            Fields = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["direction"] = direction,
                ["amount"] = amount,
            },
        };
    }

    private sealed class FakeWorld : IWorldView
    {
        private readonly IReadOnlyDictionary<LedgerId, UInt128> _balances;
        private readonly string _state;

        public FakeWorld(IReadOnlyDictionary<LedgerId, UInt128> balances, string state)
        {
            _balances = balances;
            _state = state;
        }

        public Task<WorldEntityRecord?> GetEntityAsync(long entityId, CancellationToken ct = default) =>
            Task.FromResult<WorldEntityRecord?>(new WorldEntityRecord
            {
                Id = entityId,
                State = _state,
            });

        public Task<IReadOnlyList<WorldEntityRecord>> FindNearbyAsync(
            long x, long y, long radius, int limit, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<WorldEntityRecord>>([]);

        public Task<IReadOnlyDictionary<LedgerId, UInt128>> GetBalancesAsync(
            long entityId, CancellationToken ct = default) =>
            Task.FromResult(_balances);
    }
}
