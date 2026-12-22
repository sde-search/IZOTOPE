namespace Izotope.Core.Civilizations;

/// <summary>
/// Запись каталога NPC-цивилизаций лаборатории цивилизаций (Data/civilizations.json).
/// Только метаданные профиля: балансы вещества сюда не входят.
/// </summary>
// Issue #114: модель каталога NPC-цивилизаций для лаборатории и будущего LLM-профиля.
public sealed class CivilizationDefinition
{
    // Issue #114: стабильный ID вида civ_n_xxxxxxxx (выдаёт сервер при создании).
    public string Id { get; init; } = "";

    // Issue #114: название цивилизации (1..80 символов, уникально без учёта регистра).
    public string Name { get; init; } = "";

    // Issue #114: тип цивилизации — "space" (звёздная) или "planet" (планетарная).
    public string Kind { get; init; } = CivilizationDefinitionRules.KindSpace;

    // Issue #114: краткое описание цивилизации для человека.
    public string Description { get; init; } = "";

    // Issue #114: системный промт для будущего LLM-диалога.
    public string SystemPrompt { get; init; } = "";

    // Issue #114: заметка разработчика; не отправляется в LLM и игрокам.
    public string DevComment { get; init; } = "";

    // Issue #114: выключенная цивилизация не участвует в будущих контактах/LLM.
    public bool Enabled { get; init; } = true;

    // Issue #114: приветственная фраза при первом контакте (≤280 символов).
    public string Greeting { get; init; } = "";

    // Issue #114: отношение к игроку — neutral/friendly/wary/hostile.
    public string Attitude { get; init; } = CivilizationDefinitionRules.AttitudeNeutral;

    // Issue #114: теги профиля (≤10, каждый 1..32 символа).
    public IReadOnlyList<string> Tags { get; init; } = [];

    // Issue #114: время последнего изменения в ISO-8601 (UTC, "O").
    public string UpdatedAt { get; init; } = "";
}
