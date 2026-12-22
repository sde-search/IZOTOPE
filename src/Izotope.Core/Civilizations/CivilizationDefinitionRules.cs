using System.Text.RegularExpressions;

namespace Izotope.Core.Civilizations;

/// <summary>
/// Чистые правила каталога NPC-цивилизаций: нормализация полей и проверка
/// длин/форматов/перечислимых значений. Уникальность имени и ID проверяет
/// файловое хранилище/API.
/// </summary>
// Issue #114: нормализация и валидация записи лаборатории цивилизаций.
public static class CivilizationDefinitionRules
{
    // Issue #114: допустимые типы цивилизаций.
    public const string KindSpace = "space";
    public const string KindPlanet = "planet";

    // Issue #114: допустимые отношения к игроку.
    public const string AttitudeNeutral = "neutral";
    public const string AttitudeFriendly = "friendly";
    public const string AttitudeWary = "wary";
    public const string AttitudeHostile = "hostile";

    // Issue #114: лимиты длины полей и тегов.
    public const int MaxNameLength = 80;
    public const int MaxDescriptionLength = 2000;
    public const int MaxSystemPromptLength = 4000;
    public const int MaxDevCommentLength = 2000;
    public const int MaxGreetingLength = 280;
    public const int MaxTags = 10;
    public const int MaxTagLength = 32;
    public const int MaxIdLength = 40;
    public const string IdPrefix = "civ_n_";

    private static readonly Regex IdPattern = new("^civ_n_[a-z0-9]+$", RegexOptions.Compiled);

    // Issue #114: перечислимые значения для API и UI.
    public static readonly IReadOnlyList<string> Kinds = [KindSpace, KindPlanet];
    public static readonly IReadOnlyList<string> Attitudes =
        [AttitudeNeutral, AttitudeFriendly, AttitudeWary, AttitudeHostile];

    // Issue #114: тримит строки, чистит и дедуплицирует теги (без учёта регистра).
    public static CivilizationDefinition Normalize(CivilizationDefinition definition)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var tags = new List<string>();
        foreach (var raw in definition.Tags ?? [])
        {
            var tag = (raw ?? string.Empty).Trim();
            if (tag.Length == 0 || !seen.Add(tag))
                continue;
            tags.Add(tag);
        }

        return new CivilizationDefinition
        {
            Id = (definition.Id ?? string.Empty).Trim(),
            Name = (definition.Name ?? string.Empty).Trim(),
            Kind = (definition.Kind ?? string.Empty).Trim(),
            Description = (definition.Description ?? string.Empty).Trim(),
            SystemPrompt = (definition.SystemPrompt ?? string.Empty).Trim(),
            DevComment = (definition.DevComment ?? string.Empty).Trim(),
            Enabled = definition.Enabled,
            Greeting = (definition.Greeting ?? string.Empty).Trim(),
            Attitude = (definition.Attitude ?? string.Empty).Trim(),
            Tags = tags,
            UpdatedAt = (definition.UpdatedAt ?? string.Empty).Trim(),
        };
    }

    // Issue #114: проверка полей записи; пустой Id допустим для черновика/создания.
    public static IReadOnlyList<string> Validate(CivilizationDefinition definition)
    {
        var errors = new List<string>();
        var name = (definition.Name ?? string.Empty).Trim();
        if (name.Length == 0)
            errors.Add("Название цивилизации обязательно");
        else if (name.Length > MaxNameLength)
            errors.Add($"Название длиннее {MaxNameLength} символов");
        if (HasLineBreak(name))
            errors.Add("Название не должно содержать переводы строк");

        var kind = (definition.Kind ?? string.Empty).Trim();
        if (!Kinds.Contains(kind, StringComparer.Ordinal))
            errors.Add("Тип цивилизации: space или planet");

        var description = (definition.Description ?? string.Empty).Trim();
        if (description.Length > MaxDescriptionLength)
            errors.Add($"Описание длиннее {MaxDescriptionLength} символов");

        var systemPrompt = (definition.SystemPrompt ?? string.Empty).Trim();
        if (systemPrompt.Length > MaxSystemPromptLength)
            errors.Add($"Системный промт длиннее {MaxSystemPromptLength} символов");

        var devComment = (definition.DevComment ?? string.Empty).Trim();
        if (devComment.Length > MaxDevCommentLength)
            errors.Add($"Комментарий разработчика длиннее {MaxDevCommentLength} символов");

        var greeting = (definition.Greeting ?? string.Empty).Trim();
        if (greeting.Length > MaxGreetingLength)
            errors.Add($"Приветствие длиннее {MaxGreetingLength} символов");
        if (HasLineBreak(greeting))
            errors.Add("Приветствие не должно содержать переводы строк");

        var attitude = (definition.Attitude ?? string.Empty).Trim();
        if (!Attitudes.Contains(attitude, StringComparer.Ordinal))
            errors.Add("Отношение: neutral, friendly, wary или hostile");

        var tags = definition.Tags ?? [];
        if (tags.Count > MaxTags)
            errors.Add($"Тегов не больше {MaxTags}");
        foreach (var raw in tags)
        {
            var tag = (raw ?? string.Empty).Trim();
            if (tag.Length == 0 || tag.Length > MaxTagLength)
                errors.Add($"Тег должен быть длиной 1..{MaxTagLength} символов");
            else if (HasLineBreak(tag))
                errors.Add("Тег не должен содержать переводы строк");
        }

        var id = (definition.Id ?? string.Empty).Trim();
        if (id.Length > 0 && !IsValidId(id))
            errors.Add($"ID цивилизации: {IdPrefix} + латиница/цифры, не длиннее {MaxIdLength} символов");

        return errors;
    }

    // Issue #114: Id либо пустой (создание/черновик), либо civ_n_ + [a-z0-9].
    public static bool IsValidId(string? id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > MaxIdLength)
            return false;
        return IdPattern.IsMatch(id);
    }

    private static bool HasLineBreak(string value) =>
        value.Contains('\r', StringComparison.Ordinal) || value.Contains('\n', StringComparison.Ordinal);
}
