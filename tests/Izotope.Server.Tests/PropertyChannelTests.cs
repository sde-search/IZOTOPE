using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Server.Features.Properties.Mechanics;

namespace Izotope.Server.Tests;

public class PropertyChannelTests
{
    [Fact]
    public void Key_is_free_but_limited_to_ascii_slug()
    {
        Assert.True(PropertyRules.IsValidKey("speed"));
        Assert.True(PropertyRules.IsValidKey("my_key.v1-2"));
        Assert.False(PropertyRules.IsValidKey("Скорость"));
        Assert.False(PropertyRules.IsValidKey("my key"));
        Assert.False(PropertyRules.IsValidKey(new string('a', 41)));
        Assert.False(PropertyRules.IsValidKey(""));
    }

    [Fact]
    public void Key_is_normalized_to_lowercase_and_trimmed()
    {
        Assert.Equal("speed", PropertyRules.NormalizeKey(" Speed "));
        Assert.Equal("my_key.v1-2", PropertyRules.NormalizeKey("my_key.v1-2"));
        Assert.Empty(PropertyRules.ValidateDraft("Скорость", [SubstanceLedgers.Protium], " Speed "));
    }

    [Fact]
    public void Validate_draft_accepts_empty_key_and_rejects_bad_one()
    {
        Assert.Empty(PropertyRules.ValidateDraft("Скорость", [SubstanceLedgers.Protium], ""));
        Assert.Empty(PropertyRules.ValidateDraft("Скорость", [SubstanceLedgers.Protium], "speed"));

        var cyrillic = PropertyRules.ValidateDraft("Скорость", [SubstanceLedgers.Protium], "Скорость");
        Assert.Contains(cyrillic, e => e.Contains("Ключ", StringComparison.Ordinal));

        var spaced = PropertyRules.ValidateDraft("Скорость", [SubstanceLedgers.Protium], "my key");
        Assert.Contains(spaced, e => e.Contains("Ключ", StringComparison.Ordinal));
    }

    [Fact]
    public void Draft_description_is_limited_to_one_thousand_characters()
    {
        var errors = PropertyRules.ValidateDraft(
            "Скорость", [SubstanceLedgers.Protium], "speed",
            description: new string('a', 1001));

        Assert.Contains(errors, e => e.Contains("Описание", StringComparison.Ordinal));
    }

    [Fact]
    public void Select_parameter_accepts_only_declared_options()
    {
        var schema = Izotope.Server.Features.Mechanics.Construction.ConstructionSettings.Schema;

        Assert.Empty(PropertyRules.ValidateParameters(
            new Dictionary<string, string> { ["domain"] = "ground", ["tick_unit"] = "day" }, schema));
        Assert.Contains(PropertyRules.ValidateParameters(
            new Dictionary<string, string> { ["domain"] = "water" }, schema),
            error => error.Contains("Домен", StringComparison.Ordinal));
    }

    [Fact]
    public void Channel_sums_two_properties_with_the_same_key()
    {
        var graph = Graph((SubstanceLedgers.Protium.Value, 1000), (SubstanceLedgers.Helios.Value, 1000));
        var properties = new[]
        {
            Property("a", "Скорость 1", "speed", SubstanceLedgers.Protium),
            Property("b", "Скорость 2", "speed", SubstanceLedgers.Helios),
        };

        var channel = PropertyValue.ChannelOf(graph, "speed", properties);

        Assert.Equal(new UInt128(0, 2000), channel.UsefulMass);
        Assert.Equal(new UInt128(0, 2000), channel.CellsMass);
        Assert.Equal(1000, channel.EfficiencyPermille);
    }

    [Fact]
    public void One_cell_with_two_key_substances_counts_once_by_max_share()
    {
        // 206 содержит 101 на 300‰ и 5 на 510‰. Максимум 510, а не сумма 810.
        var graph = Graph((SubstanceLedgers.Helios.Value, 1000));
        var properties = new[]
        {
            Property("a", "Протий", "speed", SubstanceLedgers.Protium),
            Property("b", "Импульс", "speed", SubstanceLedgers.Impulse),
        };

        var channel = PropertyValue.ChannelOf(graph, "speed", properties);

        Assert.Equal(new UInt128(0, 510), channel.UsefulMass);
        Assert.Equal(new UInt128(0, 1000), channel.CellsMass);
        Assert.Equal(510, channel.EfficiencyPermille);
    }

    [Fact]
    public void Channel_ignores_properties_with_another_key()
    {
        var graph = Graph((SubstanceLedgers.Protium.Value, 1000));
        var properties = new[]
        {
            Property("a", "Скорость", "speed", SubstanceLedgers.Protium),
            Property("b", "Трюм", "cargo", SubstanceLedgers.Anchor),
        };

        var channel = PropertyValue.ChannelOf(graph, "cargo", properties);

        Assert.Equal(PropertyChannel.Empty, channel);
    }

    [Fact]
    public void Speed_mechanic_uses_base_and_efficiency()
    {
        var mechanic = new SpeedMechanic();

        Assert.Equal(42, Number(mechanic, Context(1000)));
        Assert.Equal(12, Number(mechanic, Context(300)));
        Assert.Equal(21, Number(mechanic, Context(500)));
        Assert.Equal(0, Number(mechanic, Context(0)));
        Assert.Equal(1, Number(mechanic, Context(10)));
        Assert.Equal(30, Number(mechanic, Context(300, ("base", "100"))));
    }

    [Fact]
    public void Speed_mechanic_clamps_to_min_and_max()
    {
        var mechanic = new SpeedMechanic();

        Assert.Equal(420, Number(mechanic, Context(1000, ("base", "1000"))));
        Assert.Equal(1, Number(mechanic, Context(1000, ("base", "0"))));
        Assert.Equal(7, Number(mechanic, Context(300, ("base", "100"), ("max", "7"))));
        Assert.Equal(100, Number(mechanic, Context(1000, ("base", "42"), ("min", "100"), ("max", "10"))));
    }

    [Fact]
    public void Speed_mechanic_returns_zero_without_coverage()
    {
        var mechanic = new SpeedMechanic();
        var context = new MechanicContext
        {
            Cells = [],
            TotalMass = UInt128.Zero,
            Properties = [],
            Traits = MaterialTraitRegistry.Default,
            Channel = PropertyChannel.Empty,
        };

        var result = mechanic.Evaluate(context);

        Assert.Equal(MechanicResultKind.Number, result.Kind);
        Assert.Equal(0, result.Value);
        Assert.Equal(SpeedMechanic.Unit, result.Unit);
    }

    [Fact]
    public void Speed_mechanic_rejects_negative_and_max_below_min()
    {
        var mechanic = new SpeedMechanic();

        Assert.NotEmpty(mechanic.ValidateParameters(new Dictionary<string, string> { ["base"] = "-1" }));
        Assert.NotEmpty(mechanic.ValidateParameters(new Dictionary<string, string> { ["min"] = "-1" }));
        Assert.NotEmpty(mechanic.ValidateParameters(new Dictionary<string, string> { ["min"] = "10", ["max"] = "5" }));
        Assert.Empty(mechanic.ValidateParameters(new Dictionary<string, string>
        {
            ["base"] = "100",
            ["min"] = "1",
            ["max"] = "420",
        }));
    }

    [Fact]
    public void Mechanic_parameter_reads_defaults_and_rejects_garbage()
    {
        var baseParameter = new MechanicParameter
        {
            Name = "base",
            Title = "База",
            Kind = MechanicParameterKind.Number,
            DefaultValue = "42",
        };

        Assert.Equal(42, baseParameter.ParseNumber(new Dictionary<string, string>()));
        Assert.Equal(100, baseParameter.ParseNumber(new Dictionary<string, string> { ["base"] = "100" }));
        Assert.Null(baseParameter.ParseNumber(new Dictionary<string, string> { ["base"] = "abc" }));

        var negative = new MechanicParameter
        {
            Name = "base",
            Title = "База",
            DefaultValue = "-5",
        };
        Assert.Equal(-5, negative.ParseNumber(new Dictionary<string, string>()));

        var text = new MechanicParameter
        {
            Name = "note",
            Title = "Текст",
            Kind = MechanicParameterKind.Text,
            DefaultValue = "x",
        };
        Assert.Null(text.ParseNumber(new Dictionary<string, string> { ["note"] = "5" }));
    }

    [Fact]
    public void Rule_validation_checks_parameter_names_values_and_schema()
    {
        var schema = new[]
        {
            new MechanicParameter { Name = "base", Title = "База", DefaultValue = "42" },
        };

        Assert.Empty(PropertyRules.ValidateParameters(
            new Dictionary<string, string> { ["base"] = "100" }, schema));
        Assert.Contains(PropertyRules.ValidateParameters(
            new Dictionary<string, string> { ["Base"] = "100" }, schema),
            e => e.Contains("Имя параметра", StringComparison.Ordinal));
        Assert.Contains(PropertyRules.ValidateParameters(
            new Dictionary<string, string> { ["base"] = "abc" }, schema),
            e => e.Contains("целое число", StringComparison.Ordinal));
        Assert.Contains(PropertyRules.ValidateParameters(
            new Dictionary<string, string> { ["other"] = "1" }, schema),
            e => e.Contains("не знает", StringComparison.Ordinal));
        Assert.Contains(PropertyRules.ValidateParameters(
            new Dictionary<string, string> { [new string('a', 33)] = "1" }),
            e => e.Contains("Имя параметра", StringComparison.Ordinal));
        Assert.Contains(PropertyRules.ValidateParameters(
            new Dictionary<string, string> { ["base"] = new string('b', 65) }),
            e => e.Contains("64", StringComparison.Ordinal));
    }

    private static long Number(SpeedMechanic mechanic, MechanicContext context)
    {
        var result = mechanic.Evaluate(context);
        Assert.Equal(MechanicResultKind.Number, result.Kind);
        Assert.Equal(SpeedMechanic.Unit, result.Unit);
        return result.Value;
    }

    private static MechanicContext Context(
        int efficiencyPermille,
        params (string Key, string Value)[] parameters) => new()
        {
            Cells = [],
            TotalMass = new UInt128(0, 1000),
            Properties = [],
            Parameters = parameters.ToDictionary(pair => pair.Key, pair => pair.Value),
            Traits = MaterialTraitRegistry.Default,
            Channel = new PropertyChannel(
                new UInt128(0, (ulong)efficiencyPermille),
                new UInt128(0, 1000),
                efficiencyPermille),
        };

    [Fact]
    public void Channel_parameters_must_be_equal_for_same_key()
    {
        var first = Property("a", "Скорость 1", "speed", SubstanceLedgers.Protium,
            new Dictionary<string, string> { ["base"] = "42" });
        var second = Property("b", "Скорость 2", "speed", SubstanceLedgers.Protium,
            new Dictionary<string, string> { ["base"] = "100" });

        var errors = PropertyRules.ValidateChannelParameters([first, second], key => []);

        Assert.Contains(errors, e => e.Contains("разные параметры", StringComparison.Ordinal));

        var same = Property("b", "Скорость 2", "speed", SubstanceLedgers.Protium,
            new Dictionary<string, string> { ["base"] = "42" });
        Assert.Empty(PropertyRules.ValidateChannelParameters([first, same], key => []));
    }

    private static GameProperty Property(
        string id,
        string title,
        string reader,
        LedgerId substance,
        IReadOnlyDictionary<string, string>? parameters = null) => new()
    {
        Id = id,
        Title = title,
        Reader = reader,
        Substances = [substance],
        Parameters = parameters ?? new Dictionary<string, string>(),
    };

    private static BlueprintGraph Graph(params (uint LedgerId, uint Mass)[] cells) => new()
    {
        Name = "Чертёж",
        Nodes = cells.Select((cell, index) => new BlueprintGraphNode
        {
            Id = index + 1,
            Label = "Ячейка",
            LedgerId = cell.LedgerId,
            Mass = new UInt128(0, cell.Mass),
        }).ToList(),
    };
}
