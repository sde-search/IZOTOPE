namespace Izotope.Server.Features.Civilizations;

/// <summary>
/// Тело POST/PUT <c>/api/dev/civilizations</c>. Для PUT поле <c>null</c>
/// означает «не менять», пустая строка — очистить строковое поле.
/// </summary>
// Issue #114: DTO запроса лаборатории цивилизаций.
public sealed class CivilizationLabRequest
{
    public string? Name { get; set; }
    public string? Kind { get; set; }
    public string? Description { get; set; }
    public string? SystemPrompt { get; set; }
    public string? DevComment { get; set; }
    public bool? Enabled { get; set; }
    public string? Greeting { get; set; }
    public string? Attitude { get; set; }
    public List<string>? Tags { get; set; }
}
