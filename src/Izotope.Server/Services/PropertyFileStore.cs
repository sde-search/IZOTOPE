using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;

namespace Izotope.Server.Services;

/// <summary>
/// Сохранённые свойства-каналы. Встроенных карточек нет: все свойства равны,
/// любые удаляются, примеры загружаются отдельной командой.
/// Старые строки без `reader` читаются с пустым ключом.
/// </summary>
public sealed class PropertyFileStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    private readonly string _path;
    private readonly object _gate = new();
    private List<GameProperty> _properties = [];

    public PropertyFileStore(string path)
    {
        _path = path;
        _properties = Read();
    }

    public IReadOnlyDictionary<string, GameProperty> Catalog()
    {
        lock (_gate)
            return _properties.ToDictionary(p => p.Id, StringComparer.Ordinal);
    }

    public IReadOnlyList<GameProperty> List()
    {
        lock (_gate)
            return _properties.ToList();
    }

    public GameProperty Add(string title, IReadOnlyList<LedgerId> substances, string reader)
    {
        var property = new GameProperty
        {
            Id = PropertyId.FromTitle(title),
            Title = title.Trim(),
            Substances = substances.ToList(),
            Reader = PropertyRules.NormalizeKey(reader),
        };
        lock (_gate)
        {
            _properties.RemoveAll(p => p.Id == property.Id);
            _properties.Add(property);
            Write();
        }

        return property;
    }

    public GameProperty? Update(
        string id,
        string title,
        IReadOnlyList<LedgerId> substances,
        string reader)
    {
        lock (_gate)
        {
            var index = _properties.FindIndex(p => p.Id == id);
            if (index < 0)
                return null;

            var updated = _properties[index].With(title, substances, reader);
            _properties[index] = updated;
            Write();
            return updated;
        }
    }

    public bool Delete(string id)
    {
        lock (_gate)
        {
            var removed = _properties.RemoveAll(p => p.Id == id) > 0;
            if (removed)
                Write();
            return removed;
        }
    }

    /// <summary>Добавляет примеры, не перезаписывая существующие свойства. Возвращает число добавленных.</summary>
    public int SeedExamples()
    {
        lock (_gate)
        {
            var known = _properties.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
            var added = 0;
            foreach (var example in PropertyCatalog.Examples)
            {
                if (!known.Add(example.Id))
                    continue;
                _properties.Add(example);
                added++;
            }

            if (added > 0)
                Write();
            return added;
        }
    }

    /// <summary>Удаляет все свойства. Возвращает число удалённых.</summary>
    public int ClearAll()
    {
        lock (_gate)
        {
            var cleared = _properties.Count;
            if (cleared == 0)
                return 0;
            _properties = [];
            Write();
            return cleared;
        }
    }

    private List<GameProperty> Read()
    {
        if (!File.Exists(_path))
            return [];
        var body = JsonSerializer.Deserialize<List<StoredBody>>(File.ReadAllText(_path), Json) ?? [];
        return body.Select(ToProperty).Where(p => p != null).Select(p => p!).ToList();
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
        };
    }

    // Файл правят руками: элемент может быть числом, строкой или мусором.
    // Число и строка дают одно и то же, мусор молча пропускается.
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

    private void Write()
    {
        var body = _properties.Select(p => new StoredProperty
        {
            Id = p.Id,
            Title = p.Title,
            Reader = p.Reader,
            Substances = p.Substances.ToList(),
        }).ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(body, Json));
    }

    private sealed class StoredBody
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string? Reader { get; set; }
        public List<JsonElement>? Substances { get; set; }
    }

    private sealed class StoredProperty
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string Reader { get; set; } = "";
        public List<LedgerId> Substances { get; set; } = [];
    }
}
