using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;

namespace Izotope.Server.Services;

/// <summary>
/// Свойства в файле игры: новые черновики и правки встроенных карточек.
/// Свойство ссылается на вещества; старые строки с осями читаются без них.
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
    private List<GameProperty> _drafts = [];
    private List<GameProperty> _overrides = [];

    public PropertyFileStore(string path)
    {
        _path = path;
        (_drafts, _overrides) = Read();
    }

    public bool IsOverridden(string id)
    {
        lock (_gate) return _overrides.Any(p => p.Id == id);
    }

    public IReadOnlyDictionary<string, GameProperty> Catalog()
    {
        var map = PropertyCatalog.BuiltIn.ToDictionary(p => p.Id, StringComparer.Ordinal);
        lock (_gate)
        {
            foreach (var edited in _overrides)
            {
                if (map.TryGetValue(edited.Id, out var builtIn))
                    map[edited.Id] = builtIn.WithSubstances(edited.Title, edited.Substances);
            }

            foreach (var draft in _drafts)
                map[draft.Id] = draft;
        }

        return map;
    }

    public GameProperty Add(string title, IReadOnlyList<LedgerId> substances)
    {
        var draft = new GameProperty
        {
            Id = PropertyId.FromTitle(title),
            Title = title.Trim(),
            Substances = substances.ToList(),
            Reader = "",
            BuiltIn = false,
        };
        lock (_gate)
        {
            _drafts.RemoveAll(p => p.Id == draft.Id);
            _drafts.Add(draft);
            Write();
        }

        return draft;
    }

    public GameProperty? Update(string id, string title, IReadOnlyList<LedgerId> substances)
    {
        var builtIn = PropertyCatalog.BuiltIn.FirstOrDefault(p => p.Id == id);
        if (builtIn != null)
            return SaveOverride(builtIn, title, substances);

        lock (_gate)
        {
            var index = _drafts.FindIndex(p => p.Id == id);
            if (index < 0)
                return null;
            var draft = _drafts[index].WithSubstances(title, substances);
            _drafts[index] = draft;
            Write();
            return draft;
        }
    }

    public bool Delete(string id)
    {
        lock (_gate)
        {
            var removed = _drafts.RemoveAll(p => p.Id == id) > 0
                || _overrides.RemoveAll(p => p.Id == id) > 0;
            if (removed)
                Write();
            return removed;
        }
    }

    private GameProperty SaveOverride(
        GameProperty builtIn,
        string title,
        IReadOnlyList<LedgerId> substances)
    {
        var saved = builtIn.WithSubstances(title, substances);
        lock (_gate)
        {
            _overrides.RemoveAll(p => p.Id == saved.Id);
            _overrides.Add(saved);
            Write();
        }

        return saved;
    }

    private (List<GameProperty> Drafts, List<GameProperty> Overrides) Read()
    {
        if (!File.Exists(_path))
            return ([], []);
        var body = JsonSerializer.Deserialize<List<DraftBody>>(File.ReadAllText(_path), Json) ?? [];
        var drafts = new List<GameProperty>();
        var overrides = new List<GameProperty>();
        foreach (var row in body)
        {
            var property = ToProperty(row);
            if (property == null)
                continue;
            if (PropertyId.IsDraftId(row.Id))
                drafts.Add(property);
            else if (PropertyCatalog.BuiltIn.Any(p => p.Id == row.Id))
                overrides.Add(property);
        }

        return (drafts, overrides);
    }

    private static GameProperty? ToProperty(DraftBody row)
    {
        if (string.IsNullOrWhiteSpace(row.Id))
            return null;
        return new GameProperty
        {
            Id = row.Id,
            Title = row.Title,
            Substances = ParseSubstances(row.Substances),
            Reader = "",
            BuiltIn = !PropertyId.IsDraftId(row.Id),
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
        var body = _overrides.Concat(_drafts).Select(p => new StoredProperty
        {
            Id = p.Id,
            Title = p.Title,
            Substances = p.Substances.ToList(),
        }).ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(body, Json));
    }

    private sealed class DraftBody
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public List<JsonElement>? Substances { get; set; }
    }

    private sealed class StoredProperty
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public List<LedgerId> Substances { get; set; } = [];
    }
}
