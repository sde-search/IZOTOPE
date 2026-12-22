using System.Globalization;
using System.Text.Json;

namespace Izotope.Server.Features.Mechanics.Disintegration;

/// <summary>Чтение и запись состояния расщепления; массы хранятся строками UInt128.</summary>
public static class DisintegrationStateJson
{
    public const string Empty = "{\"order\":null}";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    public static DisintegrationState Parse(string? json)
    {
        DisintegrationState? state = null;
        if (!string.IsNullOrWhiteSpace(json))
        {
            try
            {
                state = JsonSerializer.Deserialize<DisintegrationState>(json, Json);
            }
            catch (JsonException)
            {
                state = null;
            }
        }

        return Normalize(state ?? new DisintegrationState());
    }

    public static string Serialize(DisintegrationState state) =>
        JsonSerializer.Serialize(Normalize(state), Json);

    public static UInt128 MassOf(string? value) =>
        UInt128.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var mass)
            ? mass
            : UInt128.Zero;

    private static DisintegrationState Normalize(DisintegrationState state)
    {
        var order = state.Order;
        if (order == null)
            return state;

        order.Initial ??= "0";
        order.Remaining ??= "0";
        if (MassOf(order.Remaining) == UInt128.Zero)
        {
            state.Order = null;
            return state;
        }
        if (MassOf(order.Initial) < MassOf(order.Remaining))
            order.Initial = order.Remaining;
        if (order.RateRemainder < 0)
            order.RateRemainder = 0;
        return state;
    }
}
