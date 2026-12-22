using System.Text.Encodings.Web;
using System.Text.Json;
using Izotope.Core.Blueprints;

namespace Izotope.Core.Mechanics.Ai;

/// <summary>Проверка, нормализация и JSON программы ИИ.</summary>
public static class AiProgramRules
{
    public const int MaxSteps = 20;
    public const int MaxNameLength = 80;
    public const int MinWaitHours = 1;
    public const int MaxWaitHours = 720;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static IReadOnlyList<string> Validate(AiProgram? program)
    {
        var errors = new List<string>();
        if (program == null)
        {
            errors.Add("Программа не задана.");
            return errors;
        }

        var normalized = Normalize(program)!;
        if (normalized.Name.Length > MaxNameLength)
            errors.Add($"Название программы: не больше {MaxNameLength} символов.");

        if (normalized.Steps.Count is < 1 or > MaxSteps)
            errors.Add($"В программе должно быть от 1 до {MaxSteps} шагов.");

        for (var i = 0; i < normalized.Steps.Count; i++)
        {
            var step = normalized.Steps[i];
            var number = i + 1;
            switch (step.Type)
            {
                case "fly_to":
                    if (string.IsNullOrWhiteSpace(step.Glyph))
                        errors.Add($"Шаг {number} (fly_to): нужен глиф сектора.");
                    break;
                case "wait":
                    if (step.Hours is < MinWaitHours or > MaxWaitHours)
                        errors.Add($"Шаг {number} (wait): часы должны быть от {MinWaitHours} до {MaxWaitHours}.");
                    break;
                case "mine":
                    ValidateMineProperty(step.Property, number, errors);
                    break;
                default:
                    errors.Add($"Шаг {number}: неизвестный тип «{step.Type}». Допустимо: fly_to, mine, wait.");
                    break;
            }
        }

        return errors;
    }

    public static AiProgram? Normalize(AiProgram? program, Func<long, long, string>? legacyToGlyph = null)
    {
        if (program == null)
            return null;

        var steps = new List<AiStep>();
        foreach (var raw in program.Steps ?? [])
        {
            var step = raw ?? new AiStep();
            var glyph = (step.Glyph ?? "").Trim();
            if (glyph.Length == 0
                && legacyToGlyph != null
                && step.X.HasValue
                && step.Y.HasValue)
            {
                glyph = (legacyToGlyph(step.X.Value, step.Y.Value) ?? "").Trim();
            }

            steps.Add(new AiStep
            {
                Type = (step.Type ?? "").Trim().ToLowerInvariant(),
                Glyph = glyph,
                ResolvedGlyph = string.IsNullOrWhiteSpace(step.ResolvedGlyph)
                    ? null
                    : step.ResolvedGlyph.Trim(),
                Hours = step.Hours,
                Property = PropertyRules.NormalizeKey(step.Property),
            });
        }

        return new AiProgram
        {
            Name = (program.Name ?? "").Trim(),
            Repeat = program.Repeat,
            Steps = steps,
        };
    }

    public static AiProgram? Parse(string? json, Func<long, long, string>? legacyToGlyph = null)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            var program = JsonSerializer.Deserialize<AiProgram>(json, Json);
            return Normalize(program, legacyToGlyph);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string Serialize(AiProgram? program) =>
        JsonSerializer.Serialize(Normalize(program), Json);

    private static void ValidateMineProperty(string property, int number, List<string> errors)
    {
        if (!PropertyRules.IsValidKey(property))
        {
            errors.Add(
                $"Шаг {number} (mine): свойство должно быть ключом из a-z, 0-9, _, ., - (до {PropertyRules.MaxKeyLength} символов).");
            return;
        }

        if (!property.StartsWith("mining.", StringComparison.Ordinal)
            || property.Length <= "mining.".Length)
        {
            errors.Add($"Шаг {number} (mine): свойство должно начинаться с mining. (например, mining.t1).");
        }
    }
}
