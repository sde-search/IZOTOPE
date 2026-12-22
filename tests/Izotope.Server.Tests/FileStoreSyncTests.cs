using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Server.Features.Materials;
using Izotope.Server.Services;
using Xunit;

namespace Izotope.Server.Tests;

/// <summary>
/// Файловые хранилища читаются несколькими процессами (игровой сервер и конструкторы).
/// Мутирующие статические реестры тесты не должны идти параллельно с остальными.
/// </summary>
[CollectionDefinition("FileStoresMutable", DisableParallelization = true)]
public class FileStoresMutableCollection
{
}

[Collection("FileStoresMutable")]
public sealed class FileStoreSyncTests
{
    private static readonly MaterialTraits SampleA = new(11, 12, 13, 14, 15, 16, 17, 18);
    private static readonly MaterialTraits SampleB = new(21, 22, 23, 24, 25, 26, 27, 28);

    [Fact]
    public void Material_traits_see_external_file_change_and_restore_deleted_entry()
    {
        var path = TempPath("material_traits.json");
        try
        {
            var live = new MaterialTraitRegistry();
            var store = new MaterialTraitFileStore(path);
            store.LoadAndApply(live);

            File.WriteAllText(path, MaterialTraitsJson(101, SampleA));
            Touch(path);

            Assert.True(store.IsOverridden(101));
            Assert.Equal(SampleA, live.GetTraits(new LedgerId(101)));

            File.WriteAllText(path, "{}");
            Touch(path);

            Assert.False(store.IsOverridden(101));
            Assert.Equal(MaterialTraitRegistry.Baseline.GetTraits(new LedgerId(101)), live.GetTraits(new LedgerId(101)));
        }
        finally
        {
            Cleanup(path);
        }
    }

    [Fact]
    public void Material_traits_two_stores_do_not_lose_each_others_saves()
    {
        var path = TempPath("material_traits.json");
        try
        {
            var live = new MaterialTraitRegistry();
            var first = new MaterialTraitFileStore(path);
            var second = new MaterialTraitFileStore(path);
            first.LoadAndApply(live);
            second.LoadAndApply(live);

            first.Save(101, SampleA, MaterialTraitRegistry.Baseline.GetTraits(new LedgerId(101)), live);
            second.Save(102, SampleB, MaterialTraitRegistry.Baseline.GetTraits(new LedgerId(102)), live);

            var raw = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(File.ReadAllText(path))!;
            Assert.Contains("101", raw.Keys);
            Assert.Contains("102", raw.Keys);
            Assert.True(first.IsOverridden(102));
            Assert.Equal(SampleA, live.GetTraits(new LedgerId(101)));
            Assert.Equal(SampleB, live.GetTraits(new LedgerId(102)));

            AssertOnlyTargetFile(path);
        }
        finally
        {
            Cleanup(path);
        }
    }

    [Fact]
    public void Recipe_store_sees_external_change_and_keeps_other_traits()
    {
        var path = TempPath("recipe_overrides.json");
        try
        {
            var live = new MaterialTraitRegistry();
            var other = new LedgerId(1);
            var custom = new MaterialTraits(101, 102, 103, 104, 105, 106, 107, 108);
            live.Override(other, custom);

            var store = new RecipeFileStore(path);
            store.Save(101,
                [new(new LedgerId(5), 7), new(new LedgerId(2), 3)],
                10,
                live);

            Assert.True(RecipeRegistry.HasOverride(new LedgerId(101)));

            File.WriteAllText(path, RecipeJson(102, 5, 6, 2, 4));
            Touch(path);

            Assert.False(store.IsOverridden(101));
            Assert.True(store.IsOverridden(102));
            Assert.False(RecipeRegistry.HasOverride(new LedgerId(101)));
            Assert.True(RecipeRegistry.HasOverride(new LedgerId(102)));
            Assert.Equal(custom, live.GetTraits(other));
            Assert.Equal(
                MaterialTraitRegistry.ComputeFromPrecursorsStatic(new LedgerId(102), live),
                live.GetTraits(new LedgerId(102)));

            File.WriteAllText(path, "{}");
            Touch(path);

            Assert.False(store.IsOverridden(102));
            Assert.False(RecipeRegistry.HasOverride(new LedgerId(102)));
            Assert.Equal(custom, live.GetTraits(other));
        }
        finally
        {
            RecipeRegistry.RemoveOverride(new LedgerId(101));
            RecipeRegistry.RemoveOverride(new LedgerId(102));
            Cleanup(path);
        }
    }

    [Fact]
    public void Recipe_store_two_instances_keep_both_recipes()
    {
        var path = TempPath("recipe_overrides.json");
        try
        {
            var live = new MaterialTraitRegistry();
            var first = new RecipeFileStore(path);
            var second = new RecipeFileStore(path);

            first.Save(101, [new(new LedgerId(5), 7), new(new LedgerId(2), 3)], 10, live);
            second.Save(102, [new(new LedgerId(5), 6), new(new LedgerId(2), 4)], 10, live);

            Assert.True(RecipeRegistry.HasOverride(new LedgerId(101)));
            Assert.True(RecipeRegistry.HasOverride(new LedgerId(102)));
            Assert.True(first.IsOverridden(102));
            Assert.True(second.IsOverridden(101));

            AssertOnlyTargetFile(path);
        }
        finally
        {
            RecipeRegistry.RemoveOverride(new LedgerId(101));
            RecipeRegistry.RemoveOverride(new LedgerId(102));
            Cleanup(path);
        }
    }

    [Fact]
    public void Substance_names_see_external_change_and_restore_default()
    {
        var path = TempPath("substance_names.json");
        try
        {
            var store = new SubstanceNameFileStore(path);
            store.LoadAndApply();

            File.WriteAllText(path, """{"101":"MyFuel"}""");
            Touch(path);

            Assert.True(store.IsOverridden(101));
            Assert.Equal("T1_MyFuel", SubstanceNames.GetName(new LedgerId(101)));

            File.WriteAllText(path, "{}");
            Touch(path);

            Assert.False(store.IsOverridden(101));
            Assert.Equal("T1_compound00", SubstanceNames.GetName(new LedgerId(101)));
        }
        finally
        {
            SubstanceNames.ResetAll();
            Cleanup(path);
        }
    }

    [Fact]
    public void Substance_names_two_instances_do_not_lose_each_others_saves()
    {
        var path = TempPath("substance_names.json");
        try
        {
            var first = new SubstanceNameFileStore(path);
            var second = new SubstanceNameFileStore(path);
            first.LoadAndApply();
            second.LoadAndApply();

            first.Save(101, "MyFuel");
            second.Save(102, "MyWater");

            var raw = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))!;
            Assert.Equal("MyFuel", raw["101"]);
            Assert.Equal("MyWater", raw["102"]);
            Assert.Equal("T1_MyFuel", SubstanceNames.GetName(new LedgerId(101)));
            Assert.Equal("T1_MyWater", SubstanceNames.GetName(new LedgerId(102)));

            second.Reset(101);
            Assert.Equal("T1_compound00", SubstanceNames.GetName(new LedgerId(101)));
            Assert.Equal("T1_MyWater", SubstanceNames.GetName(new LedgerId(102)));
            AssertOnlyTargetFile(path);
        }
        finally
        {
            SubstanceNames.ResetAll();
            Cleanup(path);
        }
    }

    [Fact]
    public void Trait_axis_names_see_external_change_and_restore_default()
    {
        var path = TempPath("trait_axis_names.json");
        try
        {
            var store = new TraitAxisNameFileStore(path);
            store.LoadAndApply();

            File.WriteAllText(path, """{"density":"Масса"}""");
            Touch(path);

            Assert.True(store.IsOverridden(TraitAxes.Density));
            Assert.Equal("Масса", TraitAxisNames.GetTitle(TraitAxes.Density));

            File.WriteAllText(path, "{}");
            Touch(path);

            Assert.False(store.IsOverridden(TraitAxes.Density));
            Assert.Equal("axis00", TraitAxisNames.GetTitle(TraitAxes.Density));
        }
        finally
        {
            TraitAxisNames.ResetAll();
            Cleanup(path);
        }
    }

    [Fact]
    public void Trait_axis_names_two_instances_do_not_lose_each_others_saves()
    {
        var path = TempPath("trait_axis_names.json");
        try
        {
            var first = new TraitAxisNameFileStore(path);
            var second = new TraitAxisNameFileStore(path);
            first.LoadAndApply();
            second.LoadAndApply();

            first.Save(TraitAxes.Density, "Масса");
            second.Save(TraitAxes.Shielding, "Защита");

            var raw = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))!;
            Assert.Equal("Масса", raw[TraitAxes.Density]);
            Assert.Equal("Защита", raw[TraitAxes.Shielding]);
            Assert.Equal("Масса", TraitAxisNames.GetTitle(TraitAxes.Density));
            Assert.Equal("Защита", TraitAxisNames.GetTitle(TraitAxes.Shielding));

            second.Reset(TraitAxes.Density);
            Assert.Equal("axis00", TraitAxisNames.GetTitle(TraitAxes.Density));
            Assert.Equal("Защита", TraitAxisNames.GetTitle(TraitAxes.Shielding));
            AssertOnlyTargetFile(path);
        }
        finally
        {
            TraitAxisNames.ResetAll();
            Cleanup(path);
        }
    }

    private static string MaterialTraitsJson(uint ledgerId, MaterialTraits traits) =>
        $$"""
        {
          "{{ledgerId}}": {
            "density": {{traits.Density}},
            "conductivity": {{traits.Conductivity}},
            "thermalResistance": {{traits.ThermalResistance}},
            "shielding": {{traits.Shielding}},
            "energyOutput": {{traits.EnergyOutput}},
            "quantumFactor": {{traits.QuantumFactor}},
            "bioCompatibility": {{traits.BioCompatibility}},
            "decayPower": {{traits.DecayPower}}
          }
        }
        """;

    private static string RecipeJson(uint ledgerId, uint first, uint firstAmount, uint second, uint secondAmount) =>
        $$"""
        {
          "{{ledgerId}}": {
            "inputs": [[{{first}}, {{firstAmount}}], [{{second}}, {{secondAmount}}]],
            "outputAmount": 10
          }
        }
        """;

    private static void Touch(string path)
    {
        var next = File.GetLastWriteTimeUtc(path).AddSeconds(1);
        File.SetLastWriteTimeUtc(path, next);
    }

    private static void AssertOnlyTargetFile(string path)
    {
        var dir = Path.GetDirectoryName(path)!;
        var files = Directory.GetFiles(dir);
        Assert.Single(files);
        Assert.Equal(path, files[0]);
        using var _ = JsonDocument.Parse(File.ReadAllText(path));
    }

    private static string TempPath(string name)
    {
        var path = Path.Combine(Path.GetTempPath(), "izotope-stores-" + Guid.NewGuid().ToString("N"), name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }

    private static void Cleanup(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (dir != null && Directory.Exists(dir))
            Directory.Delete(dir, recursive: true);
    }
}
