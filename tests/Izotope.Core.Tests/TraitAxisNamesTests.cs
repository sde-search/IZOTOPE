using Izotope.Core.Blueprints;
using Xunit;

namespace Izotope.Core.Tests;

/// <summary>
/// Подписи осей — статический реестр. Мутирующие тесты не должны идти параллельно
/// с остальными, иначе чужие переименования попадут в проверки.
/// </summary>
[CollectionDefinition("TraitAxisNamesMutable", DisableParallelization = true)]
public class TraitAxisNamesMutableCollection
{
}

[Collection("TraitAxisNamesMutable")]
public class TraitAxisNamesTests
{
    [Fact]
    public void All_eight_axes_have_two_digit_default_titles()
    {
        Assert.Equal(8, TraitAxes.All.Count);

        for (var index = 0; index < TraitAxes.All.Count; index++)
        {
            var key = TraitAxes.All[index];
            Assert.True(TraitAxes.IsKnown(key));
            Assert.Equal(index, TraitAxes.IndexOf(key));
            Assert.Equal($"axis{index:00}", TraitAxes.DefaultTitle(key));
            Assert.Equal($"axis{index:00}", TraitAxisNames.GetTitle(key));
            Assert.False(TraitAxisNames.IsOverridden(key));
        }
    }

    [Fact]
    public void Keys_match_material_traits_fields_and_order()
    {
        var fields = typeof(MaterialTraits).GetProperties()
            .Select(property => property.Name)
            .ToList();

        Assert.Equal(fields.Count, TraitAxes.All.Count);
        for (var index = 0; index < TraitAxes.All.Count; index++)
        {
            Assert.Equal(fields[index], TraitAxes.All[index], ignoreCase: true);
        }
    }

    [Fact]
    public void Override_changes_title_and_reset_returns_default()
    {
        try
        {
            TraitAxisNames.SetOverride(TraitAxes.QuantumFactor, "Ускорение");

            Assert.Equal("Ускорение", TraitAxisNames.GetTitle(TraitAxes.QuantumFactor));
            Assert.True(TraitAxisNames.IsOverridden(TraitAxes.QuantumFactor));

            TraitAxisNames.ResetOverride(TraitAxes.QuantumFactor);

            Assert.Equal("axis05", TraitAxisNames.GetTitle(TraitAxes.QuantumFactor));
            Assert.False(TraitAxisNames.IsOverridden(TraitAxes.QuantumFactor));
        }
        finally
        {
            TraitAxisNames.ResetAll();
        }
    }

    [Fact]
    public void ApplyOverrides_skips_unknown_keys_and_invalid_titles()
    {
        try
        {
            TraitAxisNames.ApplyOverrides(new Dictionary<string, string>
            {
                [TraitAxes.Density] = "  Масса  ",
                ["unknownAxis"] = "Нет такой",
                [TraitAxes.Shielding] = "   ",
                [TraitAxes.DecayPower] = "<script>",
            });

            Assert.Equal("Масса", TraitAxisNames.GetTitle(TraitAxes.Density));
            Assert.False(TraitAxisNames.IsOverridden("unknownAxis"));
            Assert.False(TraitAxisNames.IsOverridden(TraitAxes.Shielding));
            Assert.False(TraitAxisNames.IsOverridden(TraitAxes.DecayPower));
        }
        finally
        {
            TraitAxisNames.ResetAll();
        }
    }

    [Fact]
    public void SetOverride_throws_for_unknown_axis()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => TraitAxisNames.SetOverride("unknownAxis", "Имя"));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("Ускорение", true)]
    [InlineData("Ускорение 2", true)]
    [InlineData("a.b-c_d", true)]
    [InlineData("<script>", false)]
    [InlineData("x", true)]
    public void ValidateTitle_enforces_rules(string title, bool valid)
    {
        Assert.Equal(valid, TraitAxisNames.ValidateTitle(title).Count == 0);
    }

    [Fact]
    public void ValidateTitle_rejects_more_than_forty_characters()
    {
        Assert.Empty(TraitAxisNames.ValidateTitle(new string('a', 40)));
        Assert.NotEmpty(TraitAxisNames.ValidateTitle(new string('a', 41)));
    }
}
