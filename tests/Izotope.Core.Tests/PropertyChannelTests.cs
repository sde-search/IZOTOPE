using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Server.Features.Properties.Consumers;

namespace Izotope.Core.Tests;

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
    public void Speed_value_is_forty_two_at_full_efficiency_and_twelve_at_thirty()
    {
        Assert.Equal(42, SpeedConsumer.Value(1000));
        Assert.Equal(12, SpeedConsumer.Value(300));
        Assert.Equal(21, SpeedConsumer.Value(500));
        Assert.Equal(0, SpeedConsumer.Value(0));
        Assert.Equal(1, SpeedConsumer.Value(10));
    }

    private static GameProperty Property(
        string id,
        string title,
        string reader,
        LedgerId substance) => new()
    {
        Id = id,
        Title = title,
        Reader = reader,
        Substances = [substance],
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
