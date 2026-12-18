using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;

namespace Izotope.Core.Tests;

public class CraftSettingsTests
{
    [Theory]
    [InlineData(1, 60, 1)]
    [InlineData(2, 120, 2)]
    [InlineData(3, 240, 4)]
    public void Schema_has_six_parameters_with_tier_defaults(int tier, long rate, long fuelPerHour)
    {
        var schema = CraftSettings.SchemaFor(tier);

        Assert.Equal(6, schema.Count);
        Assert.Equal(
            [
                "rate",
                "speed_substance",
                "speed_coefficient_permille",
                "fuel_substance",
                "waste_substance",
                "fuel_per_hour",
            ],
            schema.Select(parameter => parameter.Name));

        var rateParameter = schema.Single(parameter => parameter.Name == "rate");
        Assert.Equal("Скорость производства", rateParameter.Title);
        Assert.Equal(MechanicParameterKind.Number, rateParameter.Kind);
        Assert.Equal("квант/ч", rateParameter.Unit);
        Assert.Equal(rate.ToString(CultureInfo.InvariantCulture), rateParameter.DefaultValue);
        Assert.Contains($"craft.t{tier}", rateParameter.Description);
        Assert.NotEmpty(rateParameter.Description);

        var speed = schema.Single(parameter => parameter.Name == "speed_substance");
        Assert.Equal("Материал скорости", speed.Title);
        Assert.Equal(MechanicParameterKind.Ledger, speed.Kind);
        Assert.Equal("209", speed.DefaultValue);
        Assert.NotEmpty(speed.Description);

        var coefficient = schema.Single(parameter => parameter.Name == "speed_coefficient_permille");
        Assert.Equal("Коэффициент скорости", coefficient.Title);
        Assert.Equal(MechanicParameterKind.Number, coefficient.Kind);
        Assert.Equal("‰", coefficient.Unit);
        Assert.Equal("500", coefficient.DefaultValue);
        Assert.NotEmpty(coefficient.Description);

        var fuel = schema.Single(parameter => parameter.Name == "fuel_substance");
        Assert.Equal("Топливо", fuel.Title);
        Assert.Equal(MechanicParameterKind.Ledger, fuel.Kind);
        Assert.Equal("101", fuel.DefaultValue);
        Assert.NotEmpty(fuel.Description);

        var waste = schema.Single(parameter => parameter.Name == "waste_substance");
        Assert.Equal("Отход сгорания", waste.Title);
        Assert.Equal(MechanicParameterKind.Ledger, waste.Kind);
        Assert.Equal("216", waste.DefaultValue);
        Assert.NotEmpty(waste.Description);

        var fuelPerHourParameter = schema.Single(parameter => parameter.Name == "fuel_per_hour");
        Assert.Equal("Расход топлива", fuelPerHourParameter.Title);
        Assert.Equal(MechanicParameterKind.Number, fuelPerHourParameter.Kind);
        Assert.Equal("квант/ч", fuelPerHourParameter.Unit);
        Assert.Equal(fuelPerHour.ToString(CultureInfo.InvariantCulture), fuelPerHourParameter.DefaultValue);
        Assert.NotEmpty(fuelPerHourParameter.Description);

        Assert.Equal($"craft.t{tier}", CraftSettings.KeyForTier(tier));
        Assert.Equal(rate, CraftSettings.DefaultRate(tier));
        Assert.Equal(fuelPerHour, CraftSettings.DefaultFuelPerHour(tier));
    }

    [Fact]
    public void Constants_and_tier_helpers_match_contract()
    {
        Assert.Equal(209u, CraftSettings.DefaultSpeedSubstance);
        Assert.Equal(500, CraftSettings.DefaultSpeedCoefficientPermille);
        Assert.Equal(101u, CraftSettings.DefaultFuelSubstance);
        Assert.Equal(216u, CraftSettings.DefaultWasteSubstance);

        Assert.True(CraftSettings.IsKnownTier(1));
        Assert.True(CraftSettings.IsKnownTier(2));
        Assert.True(CraftSettings.IsKnownTier(3));
        Assert.False(CraftSettings.IsKnownTier(0));
        Assert.False(CraftSettings.IsKnownTier(4));

        Assert.Throws<ArgumentOutOfRangeException>(() => CraftSettings.KeyForTier(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => CraftSettings.KeyForTier(4));
        Assert.Throws<ArgumentOutOfRangeException>(() => CraftSettings.DefaultRate(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => CraftSettings.DefaultFuelPerHour(4));
        Assert.Throws<ArgumentOutOfRangeException>(() => CraftSettings.SchemaFor(0));
    }

    [Theory]
    [InlineData(1, 60, 1)]
    [InlineData(2, 120, 2)]
    [InlineData(3, 240, 4)]
    public void From_empty_dictionary_returns_tier_defaults(int tier, long rate, long fuelPerHour)
    {
        var settings = CraftSettings.From(tier, new Dictionary<string, string>(StringComparer.Ordinal));

        Assert.Equal(rate, settings.RatePerHour);
        Assert.Equal(209u, settings.SpeedSubstance);
        Assert.Equal(500, settings.SpeedCoefficientPermille);
        Assert.Equal(101u, settings.FuelSubstance);
        Assert.Equal(216u, settings.WasteSubstance);
        Assert.Equal(fuelPerHour, settings.FuelPerHour);
    }

    [Fact]
    public void From_accepts_custom_values()
    {
        var settings = CraftSettings.From(2, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["rate"] = "77",
            ["speed_substance"] = "206",
            ["speed_coefficient_permille"] = "750",
            ["fuel_substance"] = "107",
            ["waste_substance"] = "216",
            ["fuel_per_hour"] = "9",
        });

        Assert.Equal(77, settings.RatePerHour);
        Assert.Equal(206u, settings.SpeedSubstance);
        Assert.Equal(750, settings.SpeedCoefficientPermille);
        Assert.Equal(107u, settings.FuelSubstance);
        Assert.Equal(216u, settings.WasteSubstance);
        Assert.Equal(9, settings.FuelPerHour);
    }

    [Fact]
    public void From_rolls_back_negative_numbers_to_defaults()
    {
        var settings = CraftSettings.From(3, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["rate"] = "-10",
            ["speed_coefficient_permille"] = "-1",
            ["fuel_per_hour"] = "-5",
        });

        Assert.Equal(240, settings.RatePerHour);
        Assert.Equal(500, settings.SpeedCoefficientPermille);
        Assert.Equal(4, settings.FuelPerHour);
    }

    [Fact]
    public void From_resolves_random_spec_deterministically_by_seed()
    {
        var parameters = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["rate"] = """{"rule":"range","min":"10","max":"100","step":"10"}""",
            ["fuel_per_hour"] = """{"rule":"range","min":"2","max":"8","step":"2"}""",
        };

        var first = CraftSettings.From(1, parameters, Randomizer.Default, 42);
        var second = CraftSettings.From(1, parameters, Randomizer.Default, 42);

        Assert.Equal(first, second);
        Assert.InRange(first.RatePerHour, 10, 100);
        Assert.InRange(first.FuelPerHour, 2, 8);
    }

    [Fact]
    public void From_uses_default_for_unknown_or_invalid_ledger()
    {
        var settings = CraftSettings.From(1, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["speed_substance"] = "999",
            ["fuel_substance"] = "abc",
            ["waste_substance"] = "-1",
        });

        Assert.Equal(209u, settings.SpeedSubstance);
        Assert.Equal(101u, settings.FuelSubstance);
        Assert.Equal(216u, settings.WasteSubstance);
    }

    [Fact]
    public void From_falls_back_fuel_and_waste_when_they_are_equal()
    {
        var settings = CraftSettings.From(1, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["fuel_substance"] = "216",
            ["waste_substance"] = "216",
        });

        Assert.Equal(101u, settings.FuelSubstance);
        Assert.Equal(216u, settings.WasteSubstance);
    }

    [Fact]
    public void Validate_accepts_empty_and_valid_parameters()
    {
        Assert.Empty(CraftSettings.Validate(1, new Dictionary<string, string>(StringComparer.Ordinal)));

        var valid = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["rate"] = """{"rule":"range","min":"10","max":"100","step":"10"}""",
            ["speed_substance"] = "209",
            ["speed_coefficient_permille"] = "500",
            ["fuel_substance"] = "101",
            ["waste_substance"] = "216",
            ["fuel_per_hour"] = "3",
        };
        Assert.Empty(CraftSettings.Validate(2, valid));
    }

    [Fact]
    public void Validate_rejects_broken_random_spec_and_negative_numbers()
    {
        var errors = CraftSettings.Validate(1, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["rate"] = "-1",
            ["speed_coefficient_permille"] = "-2",
            ["fuel_per_hour"] = "abc",
        });

        Assert.Contains(errors, error =>
            error == "Параметр «Скорость производства»: не может быть отрицательной.");
        Assert.Contains(errors, error =>
            error == "Параметр «Коэффициент скорости»: не может быть отрицательным.");
        Assert.Contains(errors, error =>
            error == "Параметр «Расход топлива»: нужно целое число или корректный RandomSpec.");

        var badSpec = CraftSettings.Validate(1, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["speed_coefficient_permille"] = """{"rule":"range","min":"20","max":"10"}""",
        });
        Assert.Contains(badSpec, error =>
            error == "Параметр «Коэффициент скорости»: нужно целое число или корректный RandomSpec.");
    }

    [Fact]
    public void Validate_rejects_unknown_ledger_and_equal_fuel_waste()
    {
        var errors = CraftSettings.Validate(1, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["speed_substance"] = "999",
            ["fuel_substance"] = "101",
            ["waste_substance"] = "101",
        });

        Assert.Contains(errors, error =>
            error == "Параметр «Материал скорости»: нужен LedgerId вещества из реестра.");
        Assert.Contains(errors, error =>
            error == "Топливо и отход сгорания не могут быть одним веществом.");

        var equalByDefault = CraftSettings.Validate(1, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["fuel_substance"] = "216",
        });
        Assert.Contains(equalByDefault, error =>
            error == "Топливо и отход сгорания не могут быть одним веществом.");
    }
}
