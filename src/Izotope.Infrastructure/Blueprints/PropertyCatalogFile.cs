using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;

namespace Izotope.Infrastructure.Blueprints;

/// <summary>
/// Чтение Data/game_properties.json одним форматом для сервера, конструктора и Genesis.
/// Старые строки без `reader` читаются с пустым ключом.
/// </summary>
public static class PropertyCatalogFile
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    public static List<GameProperty> ReadAll(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return [];

        var body = JsonSerializer.Deserialize<List<StoredBody>>(File.ReadAllText(path), Json) ?? [];
        return body.Select(ToProperty).Where(property => property != null).Select(property => property!).ToList();
    }

    /// <summary>Ищет src/Izotope.Server/Data/game_properties.json вверх от каталога сборки.</summary>
    public static string? FindDefaultPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "Izotope.Server", "Data", "game_properties.json");
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        var fallback = Path.GetFullPath(Path.Combine("src", "Izotope.Server", "Data", "game_properties.json"));
        return File.Exists(fallback) ? fallback : null;
    }

    private static GameProperty? ToProperty(StoredBody row)
    {
        if (string.IsNullOrWhiteSpace(row.Id))
            return null;

        return new GameProperty
        {
            Id = row.Id,
            Title = row.Title,
            Substances = ParseSubstances(row.Substances),
            Reader = PropertyRules.NormalizeKey(row.Reader),
            Parameters = PropertyRules.NormalizeParameters(row.Params),
            Description = row.Description ?? "",
            Automatable = row.Automatable,
        };
    }

    // Файл правят руками: элемент может быть числом, строкой или мусором.
    private static List<LedgerId> ParseSubstances(IEnumerable<JsonElement>? elements)
    {
        var result = new List<LedgerId>();
        foreach (var element in elements ?? [])
        {
            if (element.ValueKind == JsonValueKind.Number && element.TryGetUInt32(out var number))
                result.Add(new LedgerId(number));
            else if (element.ValueKind == JsonValueKind.String
                     && LedgerId.TryParse(element.GetString(), out var parsed))
                result.Add(parsed);
        }

        return result;
    }

    private sealed class StoredBody
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string? Reader { get; set; }
        public string? Description { get; set; }
        public bool Automatable { get; set; }
        public Dictionary<string, string>? Params { get; set; }
        public List<JsonElement>? Substances { get; set; }
    }
}
