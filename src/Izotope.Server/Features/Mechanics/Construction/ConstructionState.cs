using System.Globalization;
using System.Text.Json;

namespace Izotope.Server.Features.Mechanics.Construction;

/// <summary>Заказ в очереди строителя. Массы и прогресс хранятся строками (UInt128).</summary>
public sealed class ConstructionOrder
{
    public string Id { get; set; } = "";
    public string BlueprintId { get; set; } = "";
    public Dictionary<string, string> Components { get; set; } = new(StringComparer.Ordinal);
    public string TotalMass { get; set; } = "0";
    public string Progress { get; set; } = "0";
    public string? TargetEntityId { get; set; }
    public long X { get; set; }
    public long Y { get; set; }
    public long? ParentEntityId { get; set; }
    public long LastTickTurn { get; set; } = -1;
    public long ProgressRemainder { get; set; }
    public long ElapsedSeconds { get; set; }
}

/// <summary>Состояние механики `construction` в world_entities.state.construction.</summary>
public sealed class ConstructionState
{
    public List<ConstructionOrder> Orders { get; set; } = [];
    public int NextId { get; set; } = 1;
}

/// <summary>Чтение и запись состояния очереди.</summary>
public static class ConstructionStateJson
{
    public const string Empty = """{"orders":[],"nextId":1}""";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    public static ConstructionState Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json == "{}")
            return new ConstructionState();

        try
        {
            var state = JsonSerializer.Deserialize<ConstructionState>(json, Json) ?? new ConstructionState();
            Normalize(state);
            return state;
        }
        catch (JsonException)
        {
            return new ConstructionState();
        }
    }

    public static string Serialize(ConstructionState state)
    {
        Normalize(state);
        return JsonSerializer.Serialize(state, Json);
    }

    public static UInt128 MassOf(string? value) =>
        UInt128.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var mass)
            ? mass
            : UInt128.Zero;

    private static void Normalize(ConstructionState state)
    {
        state.Orders ??= [];
        foreach (var order in state.Orders)
        {
            order.Components = new Dictionary<string, string>(
                order.Components ?? [], StringComparer.Ordinal);
        }

        var max = 0;
        foreach (var order in state.Orders)
        {
            if (order.Id.StartsWith('c')
                && int.TryParse(order.Id.AsSpan(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
                max = Math.Max(max, number);
        }

        state.NextId = Math.Max(state.NextId, max + 1);
    }
}
