using System.Globalization;
using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Http;

namespace Izotope.Server.Features.Mechanics.Mining;

public static partial class MiningSettingsEndpoint
{
    public static bool HasIdempotencyKey(HttpContext http) =>
        !string.IsNullOrWhiteSpace(http.Request.Headers["Idempotency-Key"]);

    public static IResult? ValidateRequest(bool? enabled, bool hasSubstance) =>
        !enabled.HasValue && !hasSubstance
            ? Results.BadRequest(new { error = "Нужно указать enabled и/или substance" })
            : null;

    public static bool TryReadSubstance(
        JsonElement element,
        out uint? substance,
        out string? error)
    {
        substance = null;
        error = null;
        if (element.ValueKind == JsonValueKind.Null)
            return true;

        if (element.ValueKind == JsonValueKind.Number)
        {
            if (element.TryGetUInt32(out var number) && number > 0)
            {
                substance = number;
                return true;
            }
        }
        else if (element.ValueKind == JsonValueKind.String)
        {
            var text = element.GetString()?.Trim() ?? "";
            if (text.Length == 0)
                return true;
            if (uint.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                && parsed > 0)
            {
                substance = parsed;
                return true;
            }
        }

        error = "substance: нужен LedgerId вещества положительным числом.";
        return false;
    }

    public static IResult? ValidateSubstance(
        uint substance,
        IReadOnlyList<string> keys,
        out string? targetKey)
    {
        targetKey = null;
        var ledger = new LedgerId(substance);
        if (!SubstanceLedgers.AllSubstances.Contains(ledger))
        {
            return Results.BadRequest(new
            {
                error = $"substance: вещество {substance} не из реестра 58.",
            });
        }

        var tier = SubstanceLedgers.GetTier(ledger);
        if (tier is < 1 or > 3)
        {
            return Results.BadRequest(new
            {
                error = $"substance: вещество {substance} не подходит для добычи (нужен ярус 1, 2 или 3).",
            });
        }

        if (!MiningSubstances.IsAllowed(tier, ledger))
        {
            return Results.BadRequest(new
            {
                error = $"substance: вещество {substance} недопустимо для добычи яруса {tier} (шлак запрещён).",
            });
        }

        var key = MiningSettings.KeyForTier(tier);
        if (!keys.Contains(key, StringComparer.Ordinal))
        {
            return Results.BadRequest(new
            {
                error = $"У сущности нет свойства механики '{key}'.",
            });
        }

        targetKey = key;
        return null;
    }

    public static IResult? ResolveSubstanceTarget(
        uint? substance,
        string? requestedKey,
        IReadOnlyList<string> keys,
        out string? targetKey)
    {
        if (substance is uint value)
            return ValidateSubstance(value, keys, out targetKey);

        var normalized = PropertyRules.NormalizeKey(requestedKey);
        if (!MiningSubstances.TryTierOfKey(normalized, out _, out var key)
            || !keys.Contains(key, StringComparer.Ordinal))
        {
            targetKey = null;
            return Results.BadRequest(new
            {
                error = "key: нужен mining.t1, mining.t2 или mining.t3 этой сущности.",
            });
        }

        targetKey = key;
        return null;
    }

    public static List<GameProperty> Attached(
        WorldEntityRecord entity,
        IReadOnlyDictionary<string, GameProperty> catalog)
    {
        var result = new List<GameProperty>();
        foreach (var id in entity.Properties)
        {
            if (catalog.TryGetValue(id, out var property))
                result.Add(property);
        }

        return result;
    }

    public static IReadOnlyList<string> MiningKeys(IReadOnlyList<GameProperty> attached)
    {
        var keys = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in attached)
        {
            if (!MiningSubstances.TryTierOfKey(property.Reader, out _, out var key))
                continue;
            if (seen.Add(key))
                keys.Add(key);
        }

        return keys;
    }

    public static IReadOnlyList<(string Key, string Json)> BuildEnabledStates(
        WorldEntityRecord entity,
        IReadOnlyList<string> keys,
        bool enabled) =>
        BuildStates(entity, keys, enabled, hasSubstance: false, substance: null, targetKey: null);

    public static IReadOnlyList<(string Key, string Json)> BuildStates(
        WorldEntityRecord entity,
        IReadOnlyList<string> keys,
        bool? enabled,
        bool hasSubstance,
        uint? substance,
        string? targetKey)
    {
        var result = new List<(string Key, string Json)>(keys.Count);
        foreach (var key in keys)
        {
            var state = MiningStateJson.Parse(MechanicContextBuilder.ReadState(entity.State, key));
            var updated = state;
            if (enabled is bool value)
                updated = updated with { Enabled = value };
            if (hasSubstance && string.Equals(key, targetKey, StringComparison.Ordinal))
                updated = updated with { SelectedSubstance = substance };
            result.Add((key, MiningStateJson.Serialize(updated)));
        }

        return result;
    }
}
