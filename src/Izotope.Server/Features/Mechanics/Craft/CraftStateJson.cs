using System.Globalization;
using System.Text.Json;

namespace Izotope.Server.Features.Mechanics.Craft;

/// <summary>Чтение и запись состояния производства; массы хранятся строками UInt128.</summary>
public static class CraftStateJson
{
    public const string Empty = "{\"order\":null,\"nextOrderNumber\":1}";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    public static CraftState Parse(string? json)
    {
        CraftState? state = null;
        if (!string.IsNullOrWhiteSpace(json))
        {
            try
            {
                state = JsonSerializer.Deserialize<CraftState>(json, Json);
            }
            catch (JsonException)
            {
                state = null;
            }
        }

        return Normalize(state ?? new CraftState());
    }

    public static string Serialize(CraftState state) =>
        JsonSerializer.Serialize(Normalize(state), Json);

    public static UInt128 MassOf(string? value) =>
        UInt128.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var mass)
            ? mass
            : UInt128.Zero;

    private static CraftState Normalize(CraftState state)
    {
        if (state.NextOrderNumber < 1)
            state.NextOrderNumber = 1;

        if (state.Order == null)
            return state;

        state.Order.Cells ??= [];
        state.Order.Properties ??= [];
        state.Order.Components = new Dictionary<string, string>(
            state.Order.Components ?? [], StringComparer.Ordinal);
        state.Order.BlueprintId ??= "";
        state.Order.BlueprintName ??= "";
        state.Order.Category ??= "";
        state.Order.TotalMass ??= "0";
        state.Order.Progress ??= "0";
        return state;
    }
}
