using System.Globalization;
using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Server.DI;
using Izotope.Server.Features.Mechanics.Mining;
using Izotope.Server.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Core.Tests;

public class MiningMechanicTests
{
    [Fact]
    public void Schema_has_six_parameters_with_units_and_defaults()
    {
        var schema = MiningSettings.Schema;

        Assert.Equal(6, schema.Count);
        Assert.Equal(
            [
                "tier1_rate",
                "tier2_rate",
                "tier3_rate",
                "composition_trait",
                "composition_influence_permille",
                "radius",
            ],
            schema.Select(parameter => parameter.Name));

        var tier1 = schema.Single(parameter => parameter.Name == "tier1_rate");
        Assert.Equal(MechanicParameterKind.Number, tier1.Kind);
        Assert.Equal("квант/ч", tier1.Unit);
        Assert.Equal("60", tier1.DefaultValue);
        Assert.Equal("Скорость добычи T1", tier1.Title);

        var tier2 = schema.Single(parameter => parameter.Name == "tier2_rate");
        Assert.Equal(MechanicParameterKind.Number, tier2.Kind);
        Assert.Equal("квант/ч", tier2.Unit);
        Assert.Equal("40", tier2.DefaultValue);
        Assert.Equal("Скорость добычи T2", tier2.Title);

        var tier3 = schema.Single(parameter => parameter.Name == "tier3_rate");
        Assert.Equal(MechanicParameterKind.Number, tier3.Kind);
        Assert.Equal("квант/ч", tier3.Unit);
        Assert.Equal("20", tier3.DefaultValue);
        Assert.Equal("Скорость добычи T3", tier3.Title);

        var trait = schema.Single(parameter => parameter.Name == "composition_trait");
        Assert.Equal(MechanicParameterKind.Select, trait.Kind);
        Assert.Equal(TraitAxes.All.ToArray(), trait.Options.ToArray());
        Assert.Equal(
            TraitAxes.All.Select(TraitAxes.DefaultTitle).ToArray(),
            trait.OptionLabels.ToArray());
        Assert.Equal(TraitAxes.DecayPower, trait.DefaultValue);

        var influence = schema.Single(parameter => parameter.Name == "composition_influence_permille");
        Assert.Equal(MechanicParameterKind.Number, influence.Kind);
        Assert.Equal("‰", influence.Unit);
        Assert.Equal("500", influence.DefaultValue);

        var radius = schema.Single(parameter => parameter.Name == "radius");
        Assert.Equal(MechanicParameterKind.Number, radius.Kind);
        Assert.Equal("ед.", radius.Unit);
        Assert.Equal("5000", radius.DefaultValue);
    }

    [Fact]
    public void Mining_is_auto_registered()
    {
        var services = new ServiceCollection();
        services.AddPropertyMechanics();
        using var provider = services.BuildServiceProvider();

        var registry = provider.GetRequiredService<MechanicRegistry>();
        var preview = provider.GetRequiredService<PropertyMechanics>();

        Assert.IsType<MiningMechanic>(registry.Find("mining"));
        Assert.NotNull(preview.Find("mining"));

        var described = JsonSerializer.Serialize(registry.Describe());
        Assert.Contains("\"key\":\"mining\"", described);
    }

    [Fact]
    public void Validate_accepts_defaults_and_rejects_out_of_range_values()
    {
        Assert.Empty(MiningSettings.Validate(new Dictionary<string, string>(StringComparer.Ordinal)));

        var errors = MiningSettings.Validate(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["tier1_rate"] = "60",
            ["tier2_rate"] = "-1",
            ["composition_influence_permille"] = "1001",
            ["radius"] = "-5",
        });

        Assert.Equal(3, errors.Count);
        Assert.Contains(errors, error => error.Contains("Скорость добычи T2"));
        Assert.Contains(errors, error => error.Contains("Влияние состава"));
        Assert.Contains(errors, error => error.Contains("Радиус добычи"));

        var tier1Negative = MiningSettings.Validate(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["tier1_rate"] = "-1",
        });
        Assert.Contains(tier1Negative, error => error.Contains("Скорость добычи T1"));

        var tier3Negative = MiningSettings.Validate(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["tier3_rate"] = "-1",
        });
        Assert.Contains(tier3Negative, error => error.Contains("Скорость добычи T3"));

        var influenceNegative = MiningSettings.Validate(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["composition_influence_permille"] = "-1",
        });
        Assert.Contains(influenceNegative, error => error.Contains("Влияние состава"));

        var unknownTrait = MiningSettings.Validate(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["composition_trait"] = "unknown_trait",
        });
        Assert.Contains(unknownTrait, error => error.Contains("Характеристика состава"));
    }

    [Fact]
    public void From_empty_dictionary_returns_defaults()
    {
        var settings = MiningSettings.From(new Dictionary<string, string>(StringComparer.Ordinal));

        Assert.Equal(60, settings.Tier1Rate);
        Assert.Equal(40, settings.Tier2Rate);
        Assert.Equal(20, settings.Tier3Rate);
        Assert.Equal(TraitAxes.DecayPower, settings.CompositionTrait);
        Assert.Equal(500, settings.CompositionInfluencePermille);
        Assert.Equal(5000, settings.Radius);
        Assert.Equal(MiningSettings.Default, settings);
    }

    [Fact]
    public void From_rolls_back_negative_values_and_clamps_influence()
    {
        var negative = MiningSettings.From(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["tier1_rate"] = "-5",
            ["tier2_rate"] = "-1",
            ["tier3_rate"] = "-2",
            ["composition_influence_permille"] = "-10",
            ["radius"] = "-100",
        });
        Assert.Equal(MiningSettings.Default, negative);

        var clamped = MiningSettings.From(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["composition_influence_permille"] = "2000",
            ["composition_trait"] = "unknown_trait",
        });
        Assert.Equal(1000, clamped.CompositionInfluencePermille);
        Assert.Equal(TraitAxes.DecayPower, clamped.CompositionTrait);
    }

    [Fact]
    public void From_resolves_random_spec_deterministically_by_seed()
    {
        var spec = """{"rule":"range","min":"10","max":"100","step":"10"}""";
        var parameters = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["tier1_rate"] = spec,
        };

        var first = MiningSettings.From(parameters, Randomizer.Default, 42);
        var second = MiningSettings.From(parameters, Randomizer.Default, 42);

        Assert.Equal(first, second);
        Assert.InRange(first.Tier1Rate, 10, 100);
    }

    [Fact]
    public void Evaluate_returns_zero_for_empty_channel()
    {
        var context = new MechanicContext
        {
            Cells = [],
            TotalMass = UInt128.Zero,
            Properties = [MiningProperty()],
            Traits = new MaterialTraitRegistry(),
            Channel = PropertyChannel.Empty,
        };

        var result = new MiningMechanic().Evaluate(context);

        Assert.Equal(MechanicResultKind.Number, result.Kind);
        Assert.Equal(0, result.Value);
        Assert.Equal("квант/ч", result.Unit);
    }

    [Fact]
    public void Rate_uses_weighted_composition_trait_influence_and_efficiency()
    {
        var traits = new MaterialTraitRegistry();
        var anchor = new LedgerId(1);
        var cell = new MaterialFill(anchor, new UInt128(0, 1000));
        var cells = new[] { cell };
        var properties = new[] { MiningProperty() };
        var full = new PropertyChannel(new UInt128(0, 1000), new UInt128(0, 1000), 1000);

        var density = traits.GetTraits(anchor).Density;
        var densitySettings = Settings("density", 100, 0, 0, 1000);
        var densityExpected = 100 * density / 1000;
        Assert.Equal(densityExpected, MiningMath.RatePerHour(densitySettings, full, cells, properties, traits));
        Assert.Equal(100, densityExpected);

        var decay = traits.GetTraits(anchor).DecayPower;
        var decaySettings = Settings("decayPower", 100, 0, 0, 1000);
        var decayExpected = 100 * decay / 1000;
        Assert.Equal(decayExpected, MiningMath.RatePerHour(decaySettings, full, cells, properties, traits));
        Assert.Equal(5, decayExpected);

        var noInfluence = Settings("decayPower", 100, 0, 0, 0);
        Assert.Equal(100, MiningMath.RatePerHour(noInfluence, full, cells, properties, traits));

        var half = new PropertyChannel(new UInt128(0, 1000), new UInt128(0, 1000), 500);
        var halfExpected = 100 * 500 / 1000;
        Assert.Equal(halfExpected, MiningMath.RatePerHour(densitySettings, half, cells, properties, traits));

        var mechanic = new MiningMechanic();
        var context = Context(
            cells,
            properties,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["tier1_rate"] = "100",
                ["tier2_rate"] = "0",
                ["tier3_rate"] = "0",
                ["composition_trait"] = "decayPower",
                ["composition_influence_permille"] = "1000",
            },
            full,
            traits);
        var result = mechanic.Evaluate(context);

        Assert.Equal(decayExpected, result.Value);
        Assert.Equal("квант/ч", result.Unit);
    }

    [Fact]
    public void Rate_averages_trait_only_over_cells_feeding_mining_properties()
    {
        var traits = new MaterialTraitRegistry();
        var cells = new[]
        {
            new MaterialFill(new LedgerId(1), new UInt128(0, 1000)),
            new MaterialFill(new LedgerId(2), new UInt128(0, 1000)),
        };
        var properties = new[] { MiningProperty(substances: [new LedgerId(1)]) };
        var channel = new PropertyChannel(new UInt128(0, 1000), new UInt128(0, 2000), 1000);
        var settings = Settings("density", 100, 0, 0, 1000);

        Assert.Equal(100, MiningMath.RatePerHour(settings, channel, cells, properties, traits));

        // Свойств канала mining нет — берутся все ячейки: среднее (1000 + 200) / 2 = 600.
        Assert.Equal(60, MiningMath.RatePerHour(settings, channel, cells, [], traits));

        // Непустой канал, но нет кормящих ячеек: это 0, а не «ось 0».
        Assert.Equal(0, MiningMath.RatePerHour(settings, channel, [], properties, traits));
    }

    [Fact]
    public void Rate_saturates_and_does_not_throw_on_huge_values()
    {
        var traits = new MaterialTraitRegistry();
        var cells = new[] { new MaterialFill(new LedgerId(1), UInt128.MaxValue) };
        var properties = new[] { MiningProperty() };
        var hugeChannel = new PropertyChannel(UInt128.MaxValue, UInt128.MaxValue, 1000);

        var noRates = Settings("decayPower", 0, 0, 0, 0);
        Assert.Equal(0, MiningMath.RatePerHour(noRates, hugeChannel, cells, properties, traits));

        var hugeSettings = Settings("decayPower", long.MaxValue, long.MaxValue, long.MaxValue, 0);
        var hugeChannelMaxEfficiency = new PropertyChannel(UInt128.MaxValue, UInt128.MaxValue, int.MaxValue);
        Assert.Equal(
            long.MaxValue,
            MiningMath.RatePerHour(hugeSettings, hugeChannelMaxEfficiency, cells, properties, traits));

        var singleCell = Settings("decayPower", 100, 0, 0, 1000);
        Assert.Equal(5, MiningMath.RatePerHour(singleCell, hugeChannel, cells, properties, traits));
    }

    [Fact]
    public void Evaluate_is_deterministic()
    {
        var traits = new MaterialTraitRegistry();
        var cells = new[] { new MaterialFill(new LedgerId(1), new UInt128(0, 1000)) };
        var properties = new[] { MiningProperty() };
        var channel = new PropertyChannel(new UInt128(0, 1000), new UInt128(0, 1000), 1000);
        var context = Context(
            cells,
            properties,
            new Dictionary<string, string>(StringComparer.Ordinal),
            channel,
            traits);
        var mechanic = new MiningMechanic();

        Assert.Equal(mechanic.Evaluate(context), mechanic.Evaluate(context));
    }

    private static MiningSettings Settings(
        string compositionTrait,
        long tier1Rate,
        long tier2Rate,
        long tier3Rate,
        long influencePermille) =>
        MiningSettings.From(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["tier1_rate"] = tier1Rate.ToString(CultureInfo.InvariantCulture),
            ["tier2_rate"] = tier2Rate.ToString(CultureInfo.InvariantCulture),
            ["tier3_rate"] = tier3Rate.ToString(CultureInfo.InvariantCulture),
            ["composition_trait"] = compositionTrait,
            ["composition_influence_permille"] = influencePermille.ToString(CultureInfo.InvariantCulture),
        });

    private static GameProperty MiningProperty(
        IReadOnlyDictionary<string, string>? parameters = null,
        IReadOnlyList<LedgerId>? substances = null) =>
        new()
        {
            Id = "prop_mining",
            Title = "Добыча",
            Reader = "mining",
            Substances = substances ?? [new LedgerId(1)],
            Parameters = parameters ?? new Dictionary<string, string>(StringComparer.Ordinal),
        };

    private static MechanicContext Context(
        IReadOnlyList<MaterialFill> cells,
        IReadOnlyList<GameProperty> properties,
        IReadOnlyDictionary<string, string> parameters,
        PropertyChannel channel,
        MaterialTraitRegistry traits) =>
        new()
        {
            Cells = cells,
            TotalMass = new UInt128(0, 1000),
            Properties = properties,
            Parameters = parameters,
            Traits = traits,
            Channel = channel,
        };
}
