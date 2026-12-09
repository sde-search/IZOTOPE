using Izotope.Core.Constants;
using Xunit;

namespace Izotope.Core.Tests;

/// <summary>
/// Общий реестр имён — статический. Мутирующие тесты не должны идти параллельно
/// с остальными, иначе чужие переопределения попадут в проверки.
/// </summary>
[CollectionDefinition("SubstanceNamesMutable", DisableParallelization = true)]
public class SubstanceNamesMutableCollection
{
}

[Collection("SubstanceNamesMutable")]
public class SubstanceNamesTests
{
    private static readonly string[] TierSlugs = ["precursor", "compound", "material", "conglomerate"];

    [Fact]
    public void All_58_default_names_follow_tier_and_two_digit_index()
    {
        Assert.Equal(58, SubstanceLedgers.AllSubstances.Count);

        foreach (var id in SubstanceLedgers.AllSubstances)
        {
            var tier = SubstanceNames.TierOf(id);
            Assert.InRange(tier, 0, 3);

            var first = tier switch { 0 => 1u, 1 => 101u, 2 => 201u, _ => 301u };
            var expected = $"T{tier}_{TierSlugs[tier]}{(id.Value - first):00}";

            Assert.Equal(expected, SubstanceNames.GetName(id));
            Assert.Equal(expected, SubstanceNames.DefaultName(id));
            Assert.Equal($"T{tier}_", SubstanceNames.NamePrefix(id));
            Assert.Equal(expected[(expected.IndexOf('_') + 1)..], SubstanceNames.EditablePart(id));
        }
    }

    [Theory]
    [InlineData(1, "T0_precursor00")]
    [InlineData(8, "T0_precursor07")]
    [InlineData(101, "T1_compound00")]
    [InlineData(112, "T1_compound11")]
    [InlineData(201, "T2_material00")]
    [InlineData(216, "T2_material15")]
    [InlineData(301, "T3_conglomerate00")]
    [InlineData(322, "T3_conglomerate21")]
    public void Range_boundaries_have_the_agreed_names(uint ledgerId, string expected)
    {
        var id = new LedgerId(ledgerId);

        Assert.Equal(expected, SubstanceNames.GetName(id));
        Assert.Equal(expected, SubstanceNames.DefaultName(id));
    }

    [Fact]
    public void Editable_part_is_the_slug_and_index_without_prefix()
    {
        Assert.Equal("precursor00", SubstanceNames.DefaultEditablePart(SubstanceLedgers.Anchor));
        Assert.Equal("compound00", SubstanceNames.EditablePart(SubstanceLedgers.Protium));
        Assert.Equal("material15", SubstanceNames.DefaultEditablePart(SubstanceLedgers.Slag));
        Assert.Equal("T3_", SubstanceNames.NamePrefix(SubstanceLedgers.EntropyShard));
    }

    [Fact]
    public void Override_replaces_the_current_name_but_keeps_the_prefix()
    {
        try
        {
            var protium = SubstanceLedgers.Protium;
            Assert.False(SubstanceNames.IsOverridden(protium));

            SubstanceNames.SetOverride(protium, "MyFuel");

            Assert.True(SubstanceNames.IsOverridden(protium));
            Assert.Equal("T1_MyFuel", SubstanceNames.GetName(protium));
            Assert.Equal("MyFuel", SubstanceNames.EditablePart(protium));
            Assert.Equal("MyFuel", SubstanceNames.CompoundName(protium));
            Assert.Equal("T1_compound00", SubstanceNames.DefaultName(protium));
        }
        finally
        {
            SubstanceNames.ResetAll();
        }
    }

    [Fact]
    public void Precursor_rename_flows_into_precursor_name()
    {
        try
        {
            SubstanceNames.SetOverride(SubstanceLedgers.Impulse, "Core");

            Assert.Equal("Core", SubstanceNames.PrecursorName(SubstanceLedgers.Impulse));
            Assert.Equal("T0_Core", SubstanceNames.GetName(SubstanceLedgers.Impulse));
        }
        finally
        {
            SubstanceNames.ResetAll();
        }
    }

    [Fact]
    public void Reset_override_returns_the_default_name()
    {
        var protium = SubstanceLedgers.Protium;
        try
        {
            SubstanceNames.SetOverride(protium, "MyFuel");
            SubstanceNames.ResetOverride(protium);

            Assert.False(SubstanceNames.IsOverridden(protium));
            Assert.Equal("T1_compound00", SubstanceNames.GetName(protium));
        }
        finally
        {
            SubstanceNames.ResetAll();
        }
    }

    [Fact]
    public void Apply_overrides_replaces_the_snapshot_and_skips_bad_entries()
    {
        try
        {
            SubstanceNames.SetOverride(SubstanceLedgers.Anchor, "OldName");

            SubstanceNames.ApplyOverrides(new Dictionary<uint, string>
            {
                [101] = "MyFuel",
                [102] = "Bad name",
                [103] = "T1_Prefixed",
                [999] = "Unknown",
            });

            Assert.Equal("T1_MyFuel", SubstanceNames.GetName(SubstanceLedgers.Protium));
            Assert.Equal("T1_Prefixed", SubstanceNames.GetName(SubstanceLedgers.Ferrum));
            Assert.Equal("T0_precursor00", SubstanceNames.GetName(SubstanceLedgers.Anchor));
            Assert.False(SubstanceNames.IsOverridden(SubstanceLedgers.Aqua));
        }
        finally
        {
            SubstanceNames.ResetAll();
        }
    }

    [Fact]
    public void Acute_letters_digits_hyphen_and_underscore_are_valid()
    {
        Assert.Empty(SubstanceNames.ValidateEditableName("My-Fuel_01"));
        Assert.Empty(SubstanceNames.ValidateEditableName("A"));
    }

    [Fact]
    public void Empty_name_is_rejected()
    {
        Assert.NotEmpty(SubstanceNames.ValidateEditableName(""));
        Assert.NotEmpty(SubstanceNames.ValidateEditableName(null));
    }

    [Fact]
    public void Name_longer_than_40_symbols_is_rejected()
    {
        Assert.Empty(SubstanceNames.ValidateEditableName(new string('a', 40)));
        Assert.NotEmpty(SubstanceNames.ValidateEditableName(new string('a', 41)));
    }

    [Theory]
    [InlineData("My Fuel")]
    [InlineData("Протий")]
    [InlineData("my.fuel")]
    [InlineData("my/fuel")]
    public void Forbidden_symbols_are_rejected(string part)
    {
        Assert.NotEmpty(SubstanceNames.ValidateEditableName(part));
    }

    [Fact]
    public void Unknown_ledger_keeps_the_old_fallback()
    {
        var unknown = new LedgerId(99);

        Assert.Equal(-1, SubstanceNames.TierOf(unknown));
        Assert.Equal("?99", SubstanceNames.GetName(unknown));
        Assert.Equal("?99", SubstanceNames.DefaultName(unknown));
        Assert.Equal(string.Empty, SubstanceNames.NamePrefix(unknown));
        Assert.False(SubstanceNames.IsOverridden(unknown));

        Assert.Equal("?9", SubstanceNames.GetName(new LedgerId(9)));
        Assert.Equal("?113", SubstanceNames.GetName(new LedgerId(113)));
        Assert.Equal("?217", SubstanceNames.GetName(new LedgerId(217)));
        Assert.Equal("?400", SubstanceNames.GetName(new LedgerId(400)));
    }
}
