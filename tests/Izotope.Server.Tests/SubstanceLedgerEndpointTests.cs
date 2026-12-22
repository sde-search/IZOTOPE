using System.Text.Json;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Features.WorldOverview;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Tests;

[Collection("RecipeOverridesMutable")]
public class SubstanceLedgerEndpointTests
{
    [Fact]
    public async Task Substances_rows_keep_old_fields_and_add_recipe_traits_and_slag_flags()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var services = BuildServices(test);
        var before = await SubstanceLedgerEndpoint.HandleAsync(services);
        var response = Assert.IsType<SubstanceLedgerResponse>(
            Assert.IsAssignableFrom<IValueHttpResult>(before).Value);
        Assert.Equal(58, response.Substances.Count);

        // Старые поля и JSON-имена на месте.
        var protium = Assert.Single(response.Substances, row => row.LedgerId == "101");
        Assert.Equal(SubstanceNames.GetName(SubstanceLedgers.Protium), protium.Name);
        Assert.Equal("tier1", protium.Tier);
        Assert.False(protium.Balanced);
        Assert.False(protium.IsSlag);
        Assert.True(protium.Spendable);

        // T0: recipe = null, traits заполнены.
        var anchor = Assert.Single(response.Substances, row => row.LedgerId == "1");
        Assert.Equal("tier0", anchor.Tier);
        Assert.Null(anchor.Recipe);
        Assert.Equal(1000, anchor.Traits.Density);
        Assert.Equal(150, anchor.Traits.Conductivity);
        Assert.Equal(350, anchor.Traits.ThermalResistance);
        Assert.Equal(400, anchor.Traits.Shielding);
        Assert.Equal(50, anchor.Traits.EnergyOutput);
        Assert.Equal(0, anchor.Traits.QuantumFactor);
        Assert.Equal(100, anchor.Traits.BioCompatibility);
        Assert.Equal(50, anchor.Traits.DecayPower);

        // T1–T3: входы числами, прекурсоры строкой, партия строкой, имена через SubstanceNames.
        AssertRecipe(protium, SubstanceLedgers.Protium);
        var helios = Assert.Single(response.Substances, row => row.LedgerId == "206");
        Assert.Equal("tier2", helios.Tier);
        AssertRecipe(helios, new LedgerId(206));
        var star = Assert.Single(response.Substances, row => row.LedgerId == "301");
        Assert.Equal("tier3", star.Tier);
        AssertRecipe(star, new LedgerId(301));

        // Шлак: isSlag true, spendable false.
        var slag = Assert.Single(response.Substances, row => row.LedgerId == "216");
        Assert.True(slag.IsSlag);
        Assert.False(slag.Spendable);
        Assert.NotNull(slag.Recipe);

        // JSON-контракт: camelCase, ledgerId строками, recipe null у T0.
        var json = JsonSerializer.SerializeToElement(response, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        });
        var rows = json.GetProperty("substances");
        var anchorJson = rows.EnumerateArray().Single(row => row.GetProperty("ledgerId").GetString() == "1");
        Assert.Equal(JsonValueKind.Null, anchorJson.GetProperty("recipe").ValueKind);
        Assert.Equal(JsonValueKind.Number, anchorJson.GetProperty("traits").GetProperty("density").ValueKind);
        Assert.False(anchorJson.GetProperty("isSlag").GetBoolean());
        Assert.True(anchorJson.GetProperty("spendable").GetBoolean());
        Assert.Equal("1", anchorJson.GetProperty("ledgerId").GetString());
        Assert.Equal(JsonValueKind.String, anchorJson.GetProperty("name").ValueKind);
        Assert.Equal("tier0", anchorJson.GetProperty("tier").GetString());
        foreach (var oldField in new[] { "created", "free", "vault", "entropy", "balanced" })
            Assert.True(anchorJson.TryGetProperty(oldField, out _), $"missing old field {oldField}");
        var protiumJson = rows.EnumerateArray().Single(row => row.GetProperty("ledgerId").GetString() == "101");
        var recipeJson = protiumJson.GetProperty("recipe");
        Assert.Equal(JsonValueKind.Number, recipeJson.GetProperty("outputAmount").ValueKind);
        Assert.Equal(JsonValueKind.String, recipeJson.GetProperty("batch").ValueKind);
        var inputJson = recipeJson.GetProperty("inputs").EnumerateArray().First();
        Assert.Equal(JsonValueKind.String, inputJson.GetProperty("ledgerId").ValueKind);
        Assert.Equal(JsonValueKind.Number, inputJson.GetProperty("amount").ValueKind);
        var precursorJson = recipeJson.GetProperty("precursors").EnumerateArray().First();
        Assert.Equal(JsonValueKind.String, precursorJson.GetProperty("ledgerId").ValueKind);
        Assert.Equal(JsonValueKind.String, precursorJson.GetProperty("amount").ValueKind);
    }

    [Fact]
    public async Task Substances_empty_ledger_path_returns_empty_response()
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var result = await SubstanceLedgerEndpoint.HandleAsync(services);
        var response = Assert.IsType<SubstanceLedgerResponse>(
            Assert.IsAssignableFrom<IValueHttpResult>(result).Value);
        Assert.Empty(response.Substances);
        Assert.Empty(response.ByBodyKind);
    }

    [Fact]
    public async Task Substances_recipe_uses_live_registry_override_and_restores()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var id = SubstanceLedgers.Protium;
        var inputs = new List<(LedgerId Substance, ulong Amount)>
        {
            (SubstanceLedgers.Signal, 5),
            (SubstanceLedgers.Impulse, 5),
        };
        try
        {
            RecipeRegistry.SetOverride(id, inputs, 10);
            var (expectedBatch, expectedPrecursors) = RecipeRegistry.GetExactBatch(id);
            var services = BuildServices(test);
            var result = await SubstanceLedgerEndpoint.HandleAsync(services);
            var response = Assert.IsType<SubstanceLedgerResponse>(
                Assert.IsAssignableFrom<IValueHttpResult>(result).Value);
            var row = Assert.Single(response.Substances, r => r.LedgerId == "101");
            var recipe = Assert.IsType<SubstanceRecipeDto>(row.Recipe);
            Assert.Equal(10UL, recipe.OutputAmount);
            Assert.Equal(2, recipe.Inputs.Count);
            var signal = Assert.Single(recipe.Inputs, input => input.LedgerId == "7");
            Assert.Equal(5UL, signal.Amount);
            Assert.Equal(SubstanceNames.GetName(SubstanceLedgers.Signal), signal.Name);
            var impulse = Assert.Single(recipe.Inputs, input => input.LedgerId == "5");
            Assert.Equal(5UL, impulse.Amount);
            Assert.Equal(expectedBatch.ToString(), recipe.Batch);
            Assert.Equal(
                expectedPrecursors.Count,
                recipe.Precursors.Count);
            foreach (var (precursor, amount) in expectedPrecursors)
            {
                var line = Assert.Single(recipe.Precursors, p => p.LedgerId == precursor.Value.ToString());
                Assert.Equal(amount.ToString(), line.Amount);
                Assert.Equal(SubstanceNames.GetName(precursor), line.Name);
            }
        }
        finally
        {
            RecipeRegistry.RemoveOverride(id);
        }
    }

    private static ServiceProvider BuildServices(PostgresLedgerTestContext test)
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILedgerService>(test.Ledger);
        services.AddSingleton(new WorldRepository(test.ConnectionString));
        return services.BuildServiceProvider();
    }

    private static void AssertRecipe(SubstanceLedgerRowDto row, LedgerId id)
    {
        var expected = RecipeRegistry.GetRecipe(id);
        Assert.NotNull(expected);
        var recipe = Assert.IsType<SubstanceRecipeDto>(row.Recipe);
        Assert.Equal(expected!.OutputAmount, recipe.OutputAmount);
        Assert.Equal(expected.Inputs.Count, recipe.Inputs.Count);
        foreach (var input in expected.Inputs)
        {
            var line = Assert.Single(recipe.Inputs, i => i.LedgerId == input.Substance.Value.ToString());
            Assert.Equal(input.Amount, line.Amount);
            Assert.Equal(SubstanceNames.GetName(input.Substance), line.Name);
        }

        var (batch, precursors) = RecipeRegistry.GetExactBatch(id);
        Assert.Equal(batch.ToString(), recipe.Batch);
        Assert.Equal(precursors.Count, recipe.Precursors.Count);
        foreach (var (precursor, amount) in precursors)
        {
            var line = Assert.Single(recipe.Precursors, p => p.LedgerId == precursor.Value.ToString());
            Assert.Equal(amount.ToString(), line.Amount);
            Assert.Equal(SubstanceNames.GetName(precursor), line.Name);
        }
    }
}
