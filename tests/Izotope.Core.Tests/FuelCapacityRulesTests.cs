using Izotope.Core.Blueprints;
using Izotope.Core.Constants;

namespace Izotope.Core.Tests;

public class FuelCapacityRulesTests
{
    private static GameProperty Fuel(string? burnSubstance = null)
    {
        var parameters = new Dictionary<string, string>(StringComparer.Ordinal);
        if (burnSubstance != null)
            parameters["burn_substance"] = burnSubstance;

        return new GameProperty
        {
            Id = "prop_fuel",
            Title = "Топливо",
            Reader = "fuel",
            Substances = [SubstanceLedgers.Protium],
            Parameters = parameters,
        };
    }

    private static GameProperty Tank(string capacity) => new()
    {
        Id = "prop_tank_" + capacity,
        Title = "Бак",
        Reader = "tank",
        Substances = [SubstanceLedgers.Protium],
        Parameters = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["capacity"] = capacity,
        },
    };

    private static IReadOnlyDictionary<LedgerId, UInt128> Materials(ulong protium) =>
        new Dictionary<LedgerId, UInt128>
        {
            [SubstanceLedgers.Protium] = new UInt128(0, protium),
        };

    [Fact]
    public void Fuel_not_exceeding_tank_has_no_errors()
    {
        var errors = FuelCapacityRules.Validate(
            Materials(50000),
            [Fuel(), Tank("50000")],
            new UInt128(0, 1000));

        Assert.Empty(errors);
    }

    [Fact]
    public void Fuel_exceeding_tank_reports_numbers()
    {
        var errors = FuelCapacityRules.Validate(
            Materials(60000),
            [Fuel(), Tank("50000")],
            new UInt128(0, 1000));

        var error = Assert.Single(errors);
        Assert.Equal(
            "Топливо в чертеже: 60000, ёмкость бака: 50000 — уменьшите ячейку топлива или увеличьте capacity.",
            error);
    }

    [Fact]
    public void No_fuel_property_returns_empty_even_with_huge_fuel_cell()
    {
        Assert.Empty(FuelCapacityRules.Validate(
            Materials(999_999),
            [Tank("10")],
            new UInt128(0, 1)));

        Assert.Empty(FuelCapacityRules.Validate(
            Materials(999_999),
            [new GameProperty
            {
                Id = "draft",
                Title = "Черновик",
                Reader = "",
                Substances = [SubstanceLedgers.Protium],
            }],
            new UInt128(0, 1)));
    }

    [Fact]
    public void Multiple_tank_properties_use_maximum()
    {
        Assert.Empty(FuelCapacityRules.Validate(
            Materials(30000),
            [Fuel(), Tank("10000"), Tank("50000")],
            new UInt128(0, 1000)));

        var errors = FuelCapacityRules.Validate(
            Materials(60000),
            [Fuel(), Tank("10000"), Tank("50000")],
            new UInt128(0, 1000));

        var error = Assert.Single(errors);
        Assert.Contains("ёмкость бака: 50000", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_tank_property_hull_capacity_is_used()
    {
        Assert.Empty(FuelCapacityRules.Validate(
            Materials(1000),
            [Fuel()],
            new UInt128(0, 1000)));

        var errors = FuelCapacityRules.Validate(
            Materials(1500),
            [Fuel()],
            new UInt128(0, 1000));

        var error = Assert.Single(errors);
        Assert.Equal(
            "Топливо в чертеже: 1500, ёмкость бака: 1000 — уменьшите ячейку топлива или увеличьте capacity.",
            error);
    }

    [Fact]
    public void Fuel_property_without_exact_fuel_cell_reports_error()
    {
        var materials = new Dictionary<LedgerId, UInt128>
        {
            [new LedgerId(206)] = new UInt128(0, 500_000),
        };

        var errors = FuelCapacityRules.Validate(
            materials,
            [Fuel(), Tank("50000")],
            new UInt128(0, 1000));

        var error = Assert.Single(errors);
        Assert.Contains("В чертеже нет топлива:", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Fuel_property_with_other_burn_substance_checks_that_substance()
    {
        var settings = new Dictionary<LedgerId, UInt128>
        {
            [SubstanceLedgers.Protium] = new UInt128(0, 999_999),
            [SubstanceLedgers.Slag] = new UInt128(0, 60000),
        };

        var errors = FuelCapacityRules.Validate(
            settings,
            [Fuel("216"), Tank("50000")],
            new UInt128(0, 1000));

        var error = Assert.Single(errors);
        Assert.Equal(
            "Топливо в чертеже: 60000, ёмкость бака: 50000 — уменьшите ячейку топлива или увеличьте capacity.",
            error);

        var ok = new Dictionary<LedgerId, UInt128>
        {
            [SubstanceLedgers.Protium] = new UInt128(0, 999_999),
            [SubstanceLedgers.Slag] = new UInt128(0, 100),
        };
        Assert.Empty(FuelCapacityRules.Validate(
            ok,
            [Fuel("216"), Tank("50000")],
            new UInt128(0, 1000)));
    }
}
