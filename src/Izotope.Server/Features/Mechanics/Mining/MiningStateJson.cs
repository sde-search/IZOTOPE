using System.Globalization;
using System.Text.Json;
using Izotope.Core.Mechanics;

namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Чтение и запись состояния добычи; прогресс хранится строкой UInt128.</summary>
public static class MiningStateJson
{
    public static MiningState Parse(string? json)
    {
        var turn = -1L;
        var progress = UInt128.Zero;
        var enabled = true;
        uint? selected = null;
        if (!string.IsNullOrWhiteSpace(json))
        {
            try
            {
                using var document = JsonDocument.Parse(json);
                if (document.RootElement.ValueKind == JsonValueKind.Object)
                {
                    if (document.RootElement.TryGetProperty("lastTickTurn", out var turnElement)
                        && TryReadInt64(turnElement, out var parsedTurn))
                        turn = parsedTurn;

                    if (document.RootElement.TryGetProperty("progress", out var progressElement)
                        && TryReadUInt128(progressElement, out var parsedProgress))
                        progress = parsedProgress;

                    if (document.RootElement.TryGetProperty("enabled", out var enabledElement)
                        && enabledElement.ValueKind == JsonValueKind.False)
                        enabled = false;

                    if (document.RootElement.TryGetProperty("selectedSubstance", out var selectedElement)
                        || document.RootElement.TryGetProperty("substance", out selectedElement))
                    {
                        if (TryReadUInt32(selectedElement, out var parsedSelected) && parsedSelected > 0)
                            selected = parsedSelected;
                    }
                }
            }
            catch (JsonException)
            {
                turn = -1L;
                progress = UInt128.Zero;
                enabled = true;
                selected = null;
            }
        }

        return new MiningState(
            turn,
            progress % (UInt128)MiningMath.AccumulatorScale,
            enabled,
            selected);
    }

    public static string Serialize(long lastTickTurn, UInt128 progress) =>
        Serialize(new MiningState(lastTickTurn, progress, true));

    public static string Serialize(long lastTickTurn, UInt128 progress, bool enabled) =>
        Serialize(new MiningState(lastTickTurn, progress, enabled));

    public static string Serialize(MiningState state) =>
        "{\"lastTickTurn\":" + state.LastTickTurn.ToString(CultureInfo.InvariantCulture)
        + ",\"progress\":\"" + state.Progress.ToString(CultureInfo.InvariantCulture) + "\""
        + (state.SelectedSubstance is uint selected
            ? ",\"selectedSubstance\":" + selected.ToString(CultureInfo.InvariantCulture)
            : "")
        + (state.Enabled ? "" : ",\"enabled\":false") + "}";

    private static bool TryReadInt64(JsonElement element, out long value)
    {
        value = 0;
        return element.ValueKind switch
        {
            JsonValueKind.Number => element.TryGetInt64(out value),
            JsonValueKind.String => long.TryParse(
                element.GetString(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out value),
            _ => false,
        };
    }

    private static bool TryReadUInt32(JsonElement element, out uint value)
    {
        value = 0;
        return element.ValueKind switch
        {
            JsonValueKind.Number => element.TryGetUInt32(out value),
            JsonValueKind.String => uint.TryParse(
                element.GetString(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out value),
            _ => false,
        };
    }

    private static bool TryReadUInt128(JsonElement element, out UInt128 value)
    {
        value = UInt128.Zero;
        var text = element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.GetRawText(),
            _ => null,
        };
        if (string.IsNullOrWhiteSpace(text))
            return false;

        return UInt128.TryParse(
            text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }
}
