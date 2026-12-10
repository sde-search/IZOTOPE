using System.Globalization;
using System.Text.Json;
using Izotope.Core.Mechanics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Properties.Mechanics;

/// <summary>Dev-калькулятор скорости: тот же SpeedMath, без БД и UI-зависимостей.</summary>
public static class SpeedCalcEndpoint
{
    public static IEndpointRouteBuilder MapSpeedCalcEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/dev/mechanics/speed/calc", (SpeedCalcRequest request) =>
        {
            if (!TryCompute(request, out var speed, out var error))
                return Results.BadRequest(new { error });
            return Results.Ok(new { speed });
        });

        return app;
    }

    /// <summary>Чистая часть эндпоинта: разбор масс, проверка параметров и SpeedMath.</summary>
    public static bool TryCompute(
        SpeedCalcRequest request,
        out long speed,
        out string? error)
    {
        speed = 0;
        error = null;
        if (!TryMass(request.UsefulMass, out var useful)
            || !TryMass(request.Mass, out var mass)
            || !TryMass(request.CargoMass, out var cargo))
        {
            error = "usefulMass, mass, cargoMass: целые неотрицательные.";
            return false;
        }

        var parameters = request.Params
            ?? new Dictionary<string, string>(StringComparer.Ordinal);
        var errors = SpeedSettings.Validate(parameters);
        if (errors.Count > 0)
        {
            error = errors[0];
            return false;
        }

        speed = SpeedMath.Compute(SpeedSettings.From(parameters), useful, mass, cargo);
        return true;
    }

    private static bool TryMass(JsonElement value, out UInt128 mass)
    {
        mass = UInt128.Zero;
        return value.ValueKind switch
        {
            JsonValueKind.String => UInt128.TryParse(
                value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out mass),
            JsonValueKind.Number => UInt128.TryParse(
                value.GetRawText(), NumberStyles.Integer, CultureInfo.InvariantCulture, out mass),
            JsonValueKind.Undefined or JsonValueKind.Null => true,
            _ => false,
        };
    }
}
