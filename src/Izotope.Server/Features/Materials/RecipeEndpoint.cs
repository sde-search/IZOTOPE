using Izotope.Core.Blueprints;
using Izotope.Server.DI;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Materials;

/// <summary>
/// API для редактирования рецептов (состава) веществ Ярусов 1–3.
/// </summary>
public static class RecipeEndpoint
{
    [EndpointMap(EndpointHost.Both)]
    public static IEndpointRouteBuilder MapRecipeEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPut("/api/dev/recipes/{ledgerId:int}", (
            int ledgerId,
            RecipeRequest req,
            HttpContext http,
            RecipeFileStore? recipeStore) =>
        {
            if (recipeStore == null)
                return Results.Json(new { error = "Хранилище рецептов не подключено" }, statusCode: StatusCodes.Status503ServiceUnavailable);
            if (string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"]))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
            if (!Known(ledgerId))
                return Results.NotFound(new { error = "Такого вещества в реестре 58 нет" });

            var id = new LedgerId((uint)ledgerId);

            // Проверяем, что это не прекурсор (у прекурсоров нет рецепта)
            var tier = SubstanceLedgers.GetTier(id);
            if (tier == 0)
                return Results.BadRequest(new { error = "У прекурсоров (Ярус 0) нет рецепта для редактирования" });

            // Валидация входных данных
            if (req.Inputs == null || req.Inputs.Count == 0)
                return Results.BadRequest(new { error = "Нужен хотя бы один ингредиент" });

            ulong total = 0;
            var parsedInputs = new List<(LedgerId, ulong)>();
            foreach (var input in req.Inputs)
            {
                if (input.Count < 2)
                    return Results.BadRequest(new { error = "Каждый ингредиент: [ledgerId, amount]" });
                var subId = new LedgerId(input[0]);
                var amt = (ulong)input[1];
                if (!Known((int)subId.Value))
                    return Results.BadRequest(new { error = $"Неизвестный LedgerId ингредиента: {subId.Value}" });
                if (amt == 0)
                    return Results.BadRequest(new { error = $"Количество ингредиента {subId.Value} не может быть 0" });

                total += amt;
                parsedInputs.Add((subId, amt));
            }

            // Проверяем сумму: для Яруса 1 и 2 = 10, для Яруса 3 = 100
            var expectedTotal = tier == 3 ? 100UL : 10UL;
            if (total != expectedTotal)
                return Results.BadRequest(new { error = $"Сумма ингредиентов должна быть {expectedTotal}, получено {total}" });

            recipeStore.Save((uint)ledgerId, parsedInputs, expectedTotal, MaterialTraitRegistry.Default);

            return Results.Ok(Describe(id, recipeStore));
        });

        app.MapDelete("/api/dev/recipes/{ledgerId:int}", (
            int ledgerId,
            HttpContext http,
            RecipeFileStore? recipeStore) =>
        {
            if (recipeStore == null)
                return Results.Json(new { error = "Хранилище рецептов не подключено" }, statusCode: StatusCodes.Status503ServiceUnavailable);
            if (string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"]))
                return Results.BadRequest(new { error = "Нужен заголовок Idempotency-Key" });
            if (!Known(ledgerId))
                return Results.NotFound(new { error = "Такого вещества в реестре 58 нет" });

            var id = new LedgerId((uint)ledgerId);
            if (!RecipeRegistry.HasOverride(id))
                return Results.BadRequest(new { error = "Рецепт не был переопределён, сброс не требуется" });

            recipeStore.Reset((uint)ledgerId, MaterialTraitRegistry.Default);

            return Results.Ok(Describe(id, recipeStore));
        });

        return app;
    }

    private static bool Known(int ledgerId) =>
        ledgerId > 0 && SubstanceLedgers.AllSubstances.Any(id => id.Value == (uint)ledgerId);

    private static object Describe(LedgerId id, RecipeFileStore? store)
    {
        var recipe = RecipeRegistry.GetRecipe(id);
        var tier = SubstanceLedgers.GetTier(id);

        return new
        {
            ledgerId = id.Value,
            tier = (int)tier,
            recipeOverridden = store?.IsOverridden(id.Value) ?? false,
            outputAmount = recipe?.OutputAmount ?? (ulong?)null,
            inputs = recipe == null
                ? Array.Empty<object>()
                : recipe.Inputs.Select(input => new { ledgerId = input.Substance.Value, amount = input.Amount }).ToArray(),
            traits = Body(MaterialTraitRegistry.Default.GetTraits(id)),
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

/// <summary>
/// Запрос на изменение рецепта.
/// </summary>
public sealed class RecipeRequest
{
    /// <summary>Список ингредиентов: [[ledgerId, amount], ...]</summary>
    public List<List<uint>> Inputs { get; init; } = new();
}