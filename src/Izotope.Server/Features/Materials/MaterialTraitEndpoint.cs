using Izotope.Core.Blueprints;
using Izotope.Server.DI;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Materials;

/// <summary>
/// Редактор 58 веществ: чтение состава и запись характеристик в файл игры.
/// Новые LedgerId не создаются.
/// </summary>
public static class MaterialTraitEndpoint
{
    [EndpointMap(EndpointHost.Both)]
    public static IEndpointRouteBuilder MapMaterialTraitEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/dev/materials", (MaterialTraitFileStore? store) =>
            Results.Ok(SubstanceLedgers.AllSubstances.Select(id => Describe(id, store))));

        app.MapPut("/api/dev/materials/{ledgerId:int}", (
            int ledgerId,
            MaterialTraitRequest req,
            HttpContext http,
            MaterialTraitFileStore? store) =>
        {
            if (store == null)
                return Results.Json(new { error = "Файл характеристик не подключён" }, statusCode: StatusCodes.Status503ServiceUnavailable);
            if (string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"]))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
            if (!Known(ledgerId))
                return Results.NotFound(new { error = "Такого вещества в реестре 58 нет" });
            if (!MaterialTraitMath.TryCreate(
                    req.Density, req.Conductivity, req.ThermalResistance, req.Shielding,
                    req.EnergyOutput, req.QuantumFactor, req.BioCompatibility, req.DecayPower,
                    out var traits, out var error))
                return Results.BadRequest(new { error });

            var id = new LedgerId((uint)ledgerId);
            store.Save(id.Value, traits, MaterialTraitRegistry.Baseline.GetTraits(id), MaterialTraitRegistry.Default);
            return Results.Ok(Describe(id, store));
        });

        app.MapDelete("/api/dev/materials/{ledgerId:int}", (
            int ledgerId,
            HttpContext http,
            MaterialTraitFileStore? store) =>
        {
            if (store == null)
                return Results.Json(new { error = "Файл характеристик не подключён" }, statusCode: StatusCodes.Status503ServiceUnavailable);
            if (string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"]))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
            if (!Known(ledgerId))
                return Results.NotFound(new { error = "Такого вещества в реестре 58 нет" });

            var id = new LedgerId((uint)ledgerId);
            store.Reset(id.Value, MaterialTraitRegistry.Baseline.GetTraits(id), MaterialTraitRegistry.Default);
            return Results.Ok(Describe(id, store));
        });

        return app;
    }

    private static bool Known(int ledgerId) =>
        ledgerId > 0 && SubstanceLedgers.AllSubstances.Any(id => id.Value == (uint)ledgerId);

    private static object Describe(LedgerId id, MaterialTraitFileStore? store)
    {
        var live = MaterialTraitRegistry.Default.GetTraits(id);
        var baseline = MaterialTraitRegistry.Baseline.GetTraits(id);
        var recipe = RecipeRegistry.GetRecipe(id);
        var (batch, precursors) = RecipeRegistry.GetExactBatch(id);
        var tier = SubstanceLedgers.GetTier(id);

        return new
        {
            ledgerId = id.Value,
            name = SubstanceNames.GetName(id),
            defaultName = SubstanceNames.DefaultName(id),
            prefix = SubstanceNames.NamePrefix(id),
            editable = SubstanceNames.EditablePart(id),
            nameOverridden = SubstanceNames.IsOverridden(id),
            tier,
            overridden = store?.IsOverridden(id.Value) ?? false,
            recipeOverridden = RecipeRegistry.HasOverride(id),
            traits = Body(live),
            baseline = Body(baseline),
            outputAmount = recipe == null ? (ulong?)null : recipe.OutputAmount,
            inputs = recipe == null
                ? Array.Empty<object>()
                : recipe.Inputs.Select(input => new { ledgerId = input.Substance.Value, amount = input.Amount }).ToArray(),
            batch = tier == 0 ? null : batch.ToString(),
            precursors = tier == 0
                ? Array.Empty<object>()
                : precursors.Select(pair => new { ledgerId = pair.Key.Value, amount = pair.Value.ToString() }).ToArray(),
        };
    }

    private static object Body(MaterialTraits traits) => new
    {
        density = traits.Density,
        conductivity = traits.Conductivity,
        thermalResistance = traits.ThermalResistance,
        shielding = traits.Shielding,
        energyOutput = traits.EnergyOutput,
        quantumFactor = traits.QuantumFactor,
        bioCompatibility = traits.BioCompatibility,
        decayPower = traits.DecayPower,
    };
}
