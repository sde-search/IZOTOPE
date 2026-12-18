using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;

namespace Izotope.Core.Tests;

public class MiningSettingsTests
{
    [Theory]
    [InlineData(1, 60, 110u)]
    [InlineData(2, 40, 206u)]
    [InlineData(3, 20, 321u)]
    public void Schema_has_seven_parameters_with_tier_defaults(int tier, long rate, uint power)
    {
        var schema = MiningSettings.SchemaFor(tier);

        Assert.Equal(7, schema.Count);
        Assert.Equal(
            [
                "rate",
                "power_substance",
                "min_radius_days",
                "max_radius_days",
                "units_per_day",
                "target",
                "substance_pick",
            ],
            schema.Select(parameter => parameter.Name));

        var rateParameter = schema.Single(parameter => parameter.Name == "rate");
        Assert.Equal("Скорость добычи", rateParameter.Title);
        Assert.Equal(MechanicParameterKind.Number, rateParameter.Kind);
        Assert.Equal("квант/ч", rateParameter.Unit);
        Assert.Equal(rate.ToString(System.Globalization.CultureInfo.InvariantCulture), rateParameter.DefaultValue);
        Assert.NotEmpty(rateParameter.Description);

        var powerParameter = schema.Single(parameter => parameter.Name == "power_substance");
        Assert.Equal("Материал мощности", powerParameter.Title);
        Assert.Equal(MechanicParameterKind.Ledger, powerParameter.Kind);
        Assert.Equal(power.ToString(System.Globalization.CultureInfo.InvariantCulture), powerParameter.DefaultValue);
        Assert.NotEmpty(powerParameter.Description);

        var minRadius = schema.Single(parameter => parameter.Name == "min_radius_days");
        Assert.Equal("Мин. радиус звезды", minRadius.Title);
        Assert.Equal(MechanicParameterKind.Number, minRadius.Kind);
        Assert.Equal("дн.", minRadius.Unit);
        Assert.Equal("1", minRadius.DefaultValue);

        var maxRadius = schema.Single(parameter => parameter.Name == "max_radius_days");
        Assert.Equal("Макс. радиус звезды", maxRadius.Title);
        Assert.Equal(MechanicParameterKind.Number, maxRadius.Kind);
        Assert.Equal("дн.", maxRadius.Unit);
        Assert.Equal("10", maxRadius.DefaultValue);

        var unitsPerDay = schema.Single(parameter => parameter.Name == "units_per_day");
        Assert.Equal("Единиц в дне", unitsPerDay.Title);
        Assert.Equal(MechanicParameterKind.Number, unitsPerDay.Kind);
        Assert.Equal("ед.", unitsPerDay.Unit);
        Assert.Equal("1000", unitsPerDay.DefaultValue);

        var target = schema.Single(parameter => parameter.Name == "target");
        Assert.Equal("Цели", target.Title);
        Assert.Equal(MechanicParameterKind.Select, target.Kind);
        Assert.Equal(["any", "star", "planet"], target.Options);
        Assert.Equal(["Любая сущность", "Звезда", "Планета"], target.OptionLabels);
        Assert.Equal("any", target.DefaultValue);

        var pick = schema.Single(parameter => parameter.Name == "substance_pick");
        Assert.Equal("Выбор вещества цели", pick.Title);
        Assert.Equal(MechanicParameterKind.Select, pick.Kind);
        Assert.Equal(["lowest", "highest", "richest"], pick.Options);
        Assert.Equal(["Меньший LedgerId", "Больший LedgerId", "Больше всего в цели"], pick.OptionLabels);
        Assert.Equal("lowest", pick.DefaultValue);

        Assert.Equal($"mining.t{tier}", MiningSettings.KeyForTier(tier));
        Assert.Equal(rate, MiningSettings.DefaultRate(tier));
        Assert.Equal(power, MiningSettings.DefaultPowerSubstance(tier));
    }

    [Fact]
    public void Tier_helpers_throw_for_unknown_tier()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => MiningSettings.DefaultRate(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => MiningSettings.DefaultRate(4));
        Assert.Throws<ArgumentOutOfRangeException>(() => MiningSettings.DefaultPowerSubstance(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => MiningSettings.SchemaFor(4));
    }

    [Theory]
    [InlineData(1, 60, 110u)]
    [InlineData(2, 40, 206u)]
    [InlineData(3, 20, 321u)]
    public void From_empty_dictionary_returns_tier_defaults(int tier, long rate, uint power)
    {
        var settings = MiningSettings.From(tier, new Dictionary<string, string>(StringComparer.Ordinal));

        Assert.Equal(rate, settings.RatePerHour);
        Assert.Equal(power, settings.PowerSubstance);
        Assert.Equal(1, settings.MinRadiusDays);
        Assert.Equal(10, settings.MaxRadiusDays);
        Assert.Equal(1000, settings.UnitsPerDay);
        Assert.Equal("any", settings.Target);
        Assert.Equal("lowest", settings.SubstancePick);
    }

    [Fact]
    public void From_rolls_back_negative_numbers_and_non_positive_units_per_day()
    {
        var settings = MiningSettings.From(1, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["rate"] = "-5",
            ["min_radius_days"] = "-1",
            ["max_radius_days"] = "-2",
            ["units_per_day"] = "0",
        });

        Assert.Equal(60, settings.RatePerHour);
        Assert.Equal(1, settings.MinRadiusDays);
        Assert.Equal(10, settings.MaxRadiusDays);
        Assert.Equal(1000, settings.UnitsPerDay);
    }

    [Fact]
    public void From_sets_max_radius_to_min_when_max_is_smaller()
    {
        var settings = MiningSettings.From(1, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["min_radius_days"] = "5",
            ["max_radius_days"] = "2",
        });

        Assert.Equal(5, settings.MinRadiusDays);
        Assert.Equal(5, settings.MaxRadiusDays);
    }

    [Fact]
    public void From_accepts_only_power_substance_of_its_own_tier()
    {
        var own = MiningSettings.From(1, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["power_substance"] = "101",
        });
        Assert.Equal(101u, own.PowerSubstance);

        var foreign = MiningSettings.From(1, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["power_substance"] = "206",
        });
        Assert.Equal(110u, foreign.PowerSubstance);

        var unknown = MiningSettings.From(2, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["power_substance"] = "999",
        });
        Assert.Equal(206u, unknown.PowerSubstance);

        var tier3 = MiningSettings.From(3, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["power_substance"] = "321",
        });
        Assert.Equal(321u, tier3.PowerSubstance);
    }

    [Fact]
    public void From_uses_defaults_for_unknown_target_and_substance_pick()
    {
        var unknown = MiningSettings.From(1, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["target"] = "moon",
            ["substance_pick"] = "random",
        });
        Assert.Equal("any", unknown.Target);
        Assert.Equal("lowest", unknown.SubstancePick);

        var explicitValues = MiningSettings.From(1, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["target"] = "star",
            ["substance_pick"] = "richest",
        });
        Assert.Equal("star", explicitValues.Target);
        Assert.Equal("richest", explicitValues.SubstancePick);
    }

    [Fact]
    public void From_resolves_random_spec_for_rate_deterministically_by_seed()
    {
        var spec = """{"rule":"range","min":"10","max":"100","step":"10"}""";
        var parameters = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["rate"] = spec,
        };

        var first = MiningSettings.From(1, parameters, Randomizer.Default, 42);
        var second = MiningSettings.From(1, parameters, Randomizer.Default, 42);

        Assert.Equal(first, second);
        Assert.InRange(first.RatePerHour, 10, 100);
    }

    [Fact]
    public void Validate_accepts_defaults_and_valid_random_spec()
    {
        Assert.Empty(MiningSettings.Validate(1, new Dictionary<string, string>(StringComparer.Ordinal)));

        var valid = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["rate"] = """{"rule":"range","min":"10","max":"100","step":"10"}""",
            ["power_substance"] = "110",
            ["min_radius_days"] = "2",
            ["max_radius_days"] = "5",
            ["units_per_day"] = "500",
            ["target"] = "star",
            ["substance_pick"] = "highest",
        };
        Assert.Empty(MiningSettings.Validate(1, valid));
        Assert.Empty(MiningSettings.Validate(2, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["power_substance"] = "206",
        }));
        Assert.Empty(MiningSettings.Validate(3, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["power_substance"] = "321",
        }));
    }

    [Fact]
    public void Validate_rejects_negative_numbers_and_bad_parse()
    {
        var errors = MiningSettings.Validate(1, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["rate"] = "-1",
            ["min_radius_days"] = "-2",
            ["max_radius_days"] = "abc",
            ["units_per_day"] = "seven",
        });

        Assert.Contains(errors, error => error.Contains("Скорость добычи"));
        Assert.Contains(errors, error => error.Contains("Мин. радиус звезды"));
        Assert.Contains(errors, error => error.Contains("нужно целое число или корректный RandomSpec"));
        Assert.Contains(errors, error => error.Contains("Единиц в дне"));
    }

    [Fact]
    public void Validate_rejects_units_per_day_zero_and_max_less_than_min()
    {
        var zeroUnits = MiningSettings.Validate(1, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["units_per_day"] = "0",
        });
        Assert.Contains(zeroUnits, error => error.Contains("Единиц в дне") && error.Contains("больше нуля"));

        var reversed = MiningSettings.Validate(1, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["min_radius_days"] = "20",
            ["max_radius_days"] = "10",
        });
        Assert.Contains(reversed, error => error.Contains("Макс. радиус звезды") && error.Contains("не меньше минимального"));
    }

    [Fact]
    public void Validate_rejects_power_substance_of_foreign_tier_or_unknown()
    {
        var foreign = MiningSettings.Validate(1, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["power_substance"] = "206",
        });
        Assert.Contains(foreign, error => error.Contains("Материал мощности") && error.Contains("яруса 1"));

        var unknown = MiningSettings.Validate(2, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["power_substance"] = "999",
        });
        Assert.Contains(unknown, error => error.Contains("Материал мощности") && error.Contains("яруса 2"));

        var notNumber = MiningSettings.Validate(3, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["power_substance"] = "abc",
        });
        Assert.Contains(notNumber, error => error.Contains("Материал мощности") && error.Contains("яруса 3"));
    }

    [Fact]
    public void Validate_rejects_unknown_target_and_substance_pick()
    {
        var errors = MiningSettings.Validate(1, new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["target"] = "moon",
            ["substance_pick"] = "random",
        });

        Assert.Contains(errors, error =>
            error.Contains("Цели") && error.Contains("any, star, planet"));
        Assert.Contains(errors, error =>
            error.Contains("Выбор вещества цели") && error.Contains("lowest, highest, richest"));
    }
}
