using System.Text.Json;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Genesis;
using Xunit;

namespace Izotope.Server.Tests;

/// <summary>
/// Регрессия «Conservation check: FAIL» на реальных рецептах из Data/recipe_overrides.json:
/// входы в сейф яруса 1 должны ровно совпадать с синтезированным ярусом 2.
/// Раньше округление спроса до партии клало лишнюю партию в сейф.
/// </summary>
[Collection("RecipeOverridesMutable")]
public sealed class GenesisConservationPlanTests
{
    [Fact]
    public void Vault_of_tier1_matches_minted_tier2()
    {
        var overridesPath = FindDataFile("recipe_overrides.json");
        var configPath = FindDataFile("genesis_config.json");
        if (overridesPath == null || configPath == null)
            return; // данных нет — проверять нечего

        var applied = ApplyOverrides(overridesPath);
        try
        {
            var config = GenesisConfig.Load(configPath);
            var catalog = LabBlueprintCatalog.Load();

            var spawned = GenesisSpawner.Spawn(config, catalog);
            var entities = spawned.Bodies.Append(spawned.Ship).ToList();
            var compositions = GenesisComposition.Build(
                config, entities, labCatalog: catalog, targetMasses: spawned.TargetMasses);

            var bodies = compositions
                .Select(pair => (new EntityId(pair.Key), pair.Value))
                .ToList();
            var plan = GenesisSynthesisPlanner.Build(bodies, GenesisComposition.Environments(config));

            var vaultOfTier1 = plan.ToVault
                .Where(pair => SubstanceLedgers.GetTier(pair.Key) == 1)
                .Aggregate(UInt128.Zero, (sum, pair) => sum + pair.Value);
            var mintedTier2 = plan.MintToFreeSpace
                    .Where(pair => SubstanceLedgers.GetTier(pair.Key) == 2)
                    .Aggregate(UInt128.Zero, (sum, pair) => sum + pair.Value)
                + plan.MintToEntity
                    .Where(x => SubstanceLedgers.GetTier(x.Substance) == 2)
                    .Aggregate(UInt128.Zero, (sum, x) => sum + x.Amount);

            Assert.Equal(mintedTier2, vaultOfTier1);
        }
        finally
        {
            foreach (var id in applied)
                RecipeRegistry.RemoveOverride(new LedgerId(id));
        }
    }

    /// <summary>Применяет recipe_overrides.json как это делает сервер; возвращает LedgerId.</summary>
    private static List<uint> ApplyOverrides(string path)
    {
        var applied = new List<uint>();
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        foreach (var entry in doc.RootElement.EnumerateObject())
        {
            if (!uint.TryParse(entry.Name, out var ledgerId))
                continue;

            var inputs = new List<(LedgerId Substance, ulong Amount)>();
            foreach (var input in entry.Value.GetProperty("inputs").EnumerateArray())
            {
                var pair = input.EnumerateArray().ToArray();
                inputs.Add((new LedgerId(pair[0].GetUInt32()), pair[1].GetUInt64()));
            }

            var outputAmount = entry.Value.GetProperty("outputAmount").GetUInt64();
            RecipeRegistry.SetOverride(new LedgerId(ledgerId), inputs, outputAmount);
            applied.Add(ledgerId);
        }

        return applied;
    }

    private static string? FindDataFile(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            foreach (var project in new[] { "Izotope.Server", "Izotope.Genesis" })
            {
                var candidate = Path.Combine(dir.FullName, "src", project, "Data", name);
                if (File.Exists(candidate))
                    return candidate;
            }

            dir = dir.Parent;
        }

        return null;
    }
}
