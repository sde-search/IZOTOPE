using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Server.Features.Mechanics.Cargo;

namespace Izotope.Server.Tests;

public class CargoMechanicTests
{
    [Fact]
    public void Evaluate_returns_capacity_from_parameters()
    {
        var mechanic = new CargoMechanic();
        var result = mechanic.Evaluate(new MechanicContext
        {
            Cells = [],
            TotalMass = UInt128.Zero,
            Properties = [CargoProperty("2500")],
            Parameters = CargoProperty("2500").Parameters,
            Traits = MaterialTraitRegistry.Default,
        });

        Assert.Equal(MechanicResultKind.Number, result.Kind);
        Assert.Equal(2500, result.Value);
        Assert.Equal("квант", result.Unit);
    }

    [Fact]
    public async Task Put_moves_substance_from_player_ship_to_cargo()
    {
        var mechanic = new CargoMechanic();
        var runtime = Runtime(mechanic, balances: []);
        var effect = Assert.Single(await mechanic.ExecuteAsync(Command(runtime, "put", 101, "100")));

        var transfer = Assert.IsType<TransferEffect>(effect);
        Assert.Equal(new EntityId(20), transfer.From.GetEntityId());
        Assert.Equal(new EntityId(10), transfer.To.GetEntityId());
        Assert.Equal(new LedgerId(101), transfer.Asset);
        Assert.Equal(new UInt128(0, 100), transfer.Amount);
    }

    [Fact]
    public async Task Put_rejects_overflow()
    {
        var mechanic = new CargoMechanic();
        var runtime = Runtime(mechanic, balances: [(SubstanceLedgers.Protium, new UInt128(0, 950))]);

        var error = await Assert.ThrowsAsync<MechanicCommandException>(() =>
            mechanic.ExecuteAsync(Command(runtime, "put", 101, "100")));

        Assert.Contains("переполнится", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Take_moves_substance_from_cargo_to_player_ship()
    {
        var mechanic = new CargoMechanic();
        var runtime = Runtime(mechanic, balances: [(SubstanceLedgers.Protium, new UInt128(0, 500))]);

        var effect = Assert.Single(await mechanic.ExecuteAsync(Command(runtime, "take", 101, "200")));

        var transfer = Assert.IsType<TransferEffect>(effect);
        Assert.Equal(new EntityId(10), transfer.From.GetEntityId());
        Assert.Equal(new EntityId(20), transfer.To.GetEntityId());
        Assert.Equal(new UInt128(0, 200), transfer.Amount);
    }

    [Fact]
    public async Task Take_rejects_insufficient_balance()
    {
        var mechanic = new CargoMechanic();
        var runtime = Runtime(mechanic, balances: [(SubstanceLedgers.Protium, new UInt128(0, 100))]);

        var error = await Assert.ThrowsAsync<MechanicCommandException>(() =>
            mechanic.ExecuteAsync(Command(runtime, "take", 101, "200")));

        Assert.Contains("нужно", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Command_rejects_source_equal_to_target()
    {
        var mechanic = new CargoMechanic();
        var runtime = Runtime(mechanic, balances: []);

        var error = await Assert.ThrowsAsync<MechanicCommandException>(() =>
            mechanic.ExecuteAsync(Command(runtime, "put", 101, "10", source: 10)));

        Assert.Contains("совпадают", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Command_rejects_zero_amount_and_missing_property()
    {
        var mechanic = new CargoMechanic();
        var runtime = Runtime(mechanic, balances: []);

        await Assert.ThrowsAsync<MechanicCommandException>(() =>
            mechanic.ExecuteAsync(Command(runtime, "put", 101, "0")));

        var noProperty = Runtime(mechanic, balances: [], withProperty: false);
        await Assert.ThrowsAsync<MechanicCommandException>(() =>
            mechanic.ExecuteAsync(Command(noProperty, "put", 101, "10")));
    }

    [Fact]
    public void Capacity_resolves_property_over_hull_and_takes_maximum()
    {
        var hull = new UInt128(0, 50);

        var hullOnly = CargoCapacity.Resolve([], hull);
        Assert.Equal(new CargoCapacity.Result(hull, "hull"), hullOnly);

        var one = CargoCapacity.Resolve([CargoProperty("1000")], hull);
        Assert.Equal(new CargoCapacity.Result(new UInt128(0, 1000), "property"), one);

        var many = CargoCapacity.Resolve(
            [CargoProperty("500"), CargoProperty("700")], hull);
        Assert.Equal(new CargoCapacity.Result(new UInt128(0, 700), "property"), many);
    }

    private static GameProperty CargoProperty(string capacity) => new()
    {
        Id = "prop_cargo",
        Title = "ТРЮМ",
        Reader = CargoMechanic.KeyName,
        Substances = [SubstanceLedgers.Protium],
        Parameters = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["capacity"] = capacity,
        },
    };

    private static MechanicRuntimeContext Runtime(
        CargoMechanic mechanic,
        (LedgerId Ledger, UInt128 Amount)[] balances,
        bool withProperty = true)
    {
        var property = CargoProperty("1000");
        var properties = withProperty ? new[] { property } : [];
        return new MechanicRuntimeContext
        {
            Context = new MechanicContext
            {
                Cells = [],
                TotalMass = UInt128.Zero,
                Properties = properties,
                Parameters = property.Parameters,
                Traits = MaterialTraitRegistry.Default,
            },
            EntityId = new EntityId(10),
            StateJson = "{}",
            Turn = 1,
            World = new FakeWorld(balances.ToDictionary(pair => pair.Ledger, pair => pair.Amount)),
            AllProperties = properties,
            AllCells = [],
        };
    }

    private static MechanicCommandContext Command(
        MechanicRuntimeContext runtime,
        string action,
        uint substance,
        string amount,
        ulong source = 20) => new()
    {
        Runtime = runtime,
        Actor = new EntityId(1001),
        SourceEntity = new EntityId(source),
        Fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["action"] = action,
            ["substance"] = substance.ToString(),
            ["amount"] = amount,
        },
    };

    private sealed class FakeWorld : IWorldView
    {
        private readonly IReadOnlyDictionary<LedgerId, UInt128> _balances;

        public FakeWorld(IReadOnlyDictionary<LedgerId, UInt128> balances)
        {
            _balances = balances;
        }

        public Task<WorldEntityRecord?> GetEntityAsync(long entityId, CancellationToken ct = default) =>
            Task.FromResult<WorldEntityRecord?>(null);

        public Task<IReadOnlyList<WorldEntityRecord>> FindNearbyAsync(
            long x, long y, long radius, int limit, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<WorldEntityRecord>>([]);

        public Task<IReadOnlyDictionary<LedgerId, UInt128>> GetBalancesAsync(
            long entityId, CancellationToken ct = default) =>
            Task.FromResult(_balances);
    }
}
