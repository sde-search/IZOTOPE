using System.Globalization;
using System.Text.Json;
using Izotope.Core.Mechanics;

namespace Izotope.Server.Features.Mechanics;

/// <summary>Проверка полей команды по CommandSchema и приведение JSON к строкам.</summary>
public static class MechanicCommandValidation
{
    /// <summary>Валидация полей из JSON-тела команды.</summary>
    public static IReadOnlyList<string> Validate(
        ICommandMechanic mechanic,
        IReadOnlyDictionary<string, JsonElement> fields)
    {
        var errors = new List<string>();
        foreach (var field in mechanic.CommandSchema)
        {
            if (!fields.TryGetValue(field.Name, out var value)
                || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined
                || (value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(value.GetString())))
            {
                if (field.Required)
                    errors.Add($"Поле «{field.Title}» обязательно.");
                continue;
            }

            switch (field.Kind)
            {
                case CommandFieldKind.Text when value.ValueKind != JsonValueKind.String:
                    errors.Add($"Поле «{field.Title}»: нужен текст.");
                    break;
                case CommandFieldKind.Number when !Parse(value, out _):
                    errors.Add($"Поле «{field.Title}»: нужно целое число.");
                    break;
                case CommandFieldKind.Entity when !Parse(value, out _):
                    errors.Add($"Поле «{field.Title}»: нужен EntityId.");
                    break;
                case CommandFieldKind.Ledger when !Parse(value, out _):
                    errors.Add($"Поле «{field.Title}»: нужен LedgerId.");
                    break;
                case CommandFieldKind.LedgerMap:
                    ValidateLedgerMap(field, value, errors);
                    break;
                case CommandFieldKind.Select:
                    if (value.ValueKind != JsonValueKind.String
                        || !field.Options.Contains(value.GetString() ?? "", StringComparer.Ordinal))
                        errors.Add($"Поле «{field.Title}»: допустимые значения — {string.Join(", ", field.Options)}.");
                    break;
            }
        }

        return errors;
    }

    /// <summary>Совместимая валидация строковых полей (старые клиенты и тесты).</summary>
    public static IReadOnlyList<string> Validate(
        ICommandMechanic mechanic,
        IReadOnlyDictionary<string, string> fields)
    {
        var errors = new List<string>();
        foreach (var field in mechanic.CommandSchema)
        {
            fields.TryGetValue(field.Name, out var value);
            if (string.IsNullOrWhiteSpace(value))
            {
                if (field.Required)
                    errors.Add($"Поле «{field.Title}» обязательно.");
                continue;
            }

            switch (field.Kind)
            {
                case CommandFieldKind.Number when !long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _):
                    errors.Add($"Поле «{field.Title}»: нужно целое число.");
                    break;
                case CommandFieldKind.Entity when !ulong.TryParse(value, out _):
                    errors.Add($"Поле «{field.Title}»: нужен EntityId.");
                    break;
                case CommandFieldKind.Ledger when !uint.TryParse(value, out _):
                    errors.Add($"Поле «{field.Title}»: нужен LedgerId.");
                    break;
                case CommandFieldKind.LedgerMap:
                    try
                    {
                        using var document = JsonDocument.Parse(value);
                        ValidateLedgerMap(field, document.RootElement, errors);
                    }
                    catch (JsonException)
                    {
                        errors.Add($"Поле «{field.Title}»: нужен объект «LedgerId → количество».");
                    }

                    break;
                case CommandFieldKind.Select when !field.Options.Contains(value, StringComparer.Ordinal):
                    errors.Add($"Поле «{field.Title}»: допустимые значения — {string.Join(", ", field.Options)}.");
                    break;
            }
        }

        return errors;
    }

    private static void ValidateLedgerMap(
        CommandField field,
        JsonElement value,
        List<string> errors)
    {
        if (value.ValueKind != JsonValueKind.Object)
        {
            errors.Add($"Поле «{field.Title}»: нужен объект «LedgerId → количество».");
            return;
        }

        var any = false;
        foreach (var property in value.EnumerateObject())
        {
            if (!uint.TryParse(property.Name, out _))
            {
                errors.Add($"Поле «{field.Title}»: ключ «{property.Name}» — не LedgerId.");
                continue;
            }

            any = true;
            if (!TryMass(property.Value, out var mass) || mass == UInt128.Zero)
                errors.Add($"Поле «{field.Title}»: количество вещества {property.Name} — положительное целое.");
        }

        if (!any)
            errors.Add($"Поле «{field.Title}»: нужен хотя бы один компонент.");
    }

    private static bool Parse(JsonElement value, out long parsed)
    {
        parsed = 0;
        return value.ValueKind switch
        {
            JsonValueKind.Number => value.TryGetInt64(out parsed),
            JsonValueKind.String => long.TryParse(
                value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed),
            _ => false,
        };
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
            _ => false,
        };
    }

    public static Dictionary<string, string> ToFields(
        IReadOnlyDictionary<string, JsonElement> fields)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in fields)
        {
            result[name] = value.ValueKind switch
            {
                JsonValueKind.String => value.GetString() ?? "",
                JsonValueKind.Object or JsonValueKind.Array => value.GetRawText(),
                _ => value.GetRawText(),
            };
        }

        return result;
    }
}
