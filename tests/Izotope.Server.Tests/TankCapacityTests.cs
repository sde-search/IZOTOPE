using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Server.Features.Mechanics.Tank;
using Izotope.Server.Services;

namespace Izotope.Server.Tests;

public class TankCapacityTests
{
    [Fact]
    public void Property_capacity_wins_over_hull()
    {
        var result = TankCapacity.Resolve([Tank("50000")], new UInt128(0, 10000));
        Assert.Equal(new UInt128(0, 50000), result.Capacity);
        Assert.Equal("property", result.Source);
    }

    [Fact]
    public void Multiple_tank_properties_take_maximum()
    {
        var result = TankCapacity.Resolve(
            [Tank("20000"), Tank("50000"), Tank("30000")],
            new UInt128(0, 10000));
        Assert.Equal(new UInt128(0, 50000), result.Capacity);
    }

    [Fact]
    public void No_property_keeps_hull_and_bad_values_use_default()
    {
        Assert.Equal(new UInt128(0, 777),
            TankCapacity.Resolve([], new UInt128(0, 777)).Capacity);
        Assert.Equal(new UInt128(0, 10000), TankCapacity.Resolve([Tank("")], UInt128.Zero).Capacity);
        Assert.Equal(new UInt128(0, 10000), TankCapacity.Resolve([Tank("-5")], UInt128.Zero).Capacity);
    }

    [Fact]
    public void Random_capacity_is_stable_for_seed()
    {
        var random = """{"rule":"range","min":"10000","max":"50000","step":"1000"}""";
        var first = TankCapacity.Resolve([Tank(random)], UInt128.Zero, Randomizer.Default, 7);
        var again = TankCapacity.Resolve([Tank(random)], UInt128.Zero, Randomizer.Default, 7);
        Assert.Equal(first.Capacity, again.Capacity);
        Assert.InRange(first.Capacity, new UInt128(0, 10000), new UInt128(0, 50000));
    }

    [Fact]
    public void Mechanic_evaluates_capacity_and_is_registered()
    {
        var mechanic = new TankMechanic();
        var context = new MechanicContext
        {
            Cells = [],
            TotalMass = UInt128.Zero,
            Properties = [],
            Parameters = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["capacity"] = "50000",
            },
            Traits = MaterialTraitRegistry.Default,
        };

        Assert.Equal("tank", mechanic.Key);
        Assert.Equal(50000, mechanic.Evaluate(context).Value);
        Assert.Equal("квант", mechanic.Evaluate(context).Unit);
    }

    private static GameProperty Tank(string capacity) => new()
    {
        Id = "prop_tank",
        Title = "Топливный бак",
        Reader = TankCapacity.Key,
        Substances = [SubstanceLedgers.Protium],
        Parameters = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["capacity"] = capacity,
        },
    };
}
