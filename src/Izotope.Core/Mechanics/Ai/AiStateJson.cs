using System.Text.Encodings.Web;
using System.Text.Json;

namespace Izotope.Core.Mechanics.Ai;

/// <summary>Чтение и запись состояния механики ai; устойчиво к пустому и старому JSON.</summary>
public static class AiStateJson
{
    public const string Empty =
        "{\"program\":null,\"enabled\":false,\"stepIndex\":0,\"waitTurns\":0,\"status\":\"idle\",\"message\":\"\",\"lastTickTurn\":0,\"lastPositionGlyph\":\"\",\"stuckTicks\":0}";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static AiState Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new AiState();

        try
        {
            var state = JsonSerializer.Deserialize<AiState>(json, Json);
            return Normalize(state ?? new AiState());
        }
        catch (JsonException)
        {
            return new AiState();
        }
    }

    public static string Serialize(AiState state) =>
        JsonSerializer.Serialize(Normalize(state), Json);

    private static AiState Normalize(AiState state)
    {
        state.Program = AiProgramRules.Normalize(state.Program);
        state.Status = string.IsNullOrWhiteSpace(state.Status) ? "idle" : state.Status.Trim();
        state.Message ??= "";
        state.LastPositionGlyph ??= "";
        if (state.StepIndex < 0)
            state.StepIndex = 0;
        if (state.WaitTurns < 0)
            state.WaitTurns = 0;
        if (state.StuckTicks < 0)
            state.StuckTicks = 0;
        return state;
    }
}
