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
    private DateTime _lastWriteUtc;
    private long _lastLength;

    public PropertyFileStore(string path)
    {
        _path = path;
        _properties = Read();
        CaptureStamp();
    }

    public IReadOnlyDictionary<string, GameProperty> Catalog()
    {
        lock (_gate)
        {
            RefreshIfChanged();
            return _properties.ToDictionary(p => p.Id, StringComparer.Ordinal);
        }
    }

    public IReadOnlyList<GameProperty> List()
    {
        lock (_gate)
        {
            RefreshIfChanged();
            return _properties.ToList();
        }
    }

    public GameProperty Add(
        string title,
        IReadOnlyList<LedgerId> substances,
        string reader,
        IReadOnlyDictionary<string, string>? parameters,
        string? description = null)
    {
        var property = new GameProperty
        {
            Id = PropertyId.FromTitle(title),
            Title = title.Trim(),
            Substances = substances.ToList(),
            Reader = PropertyRules.NormalizeKey(reader),
            Parameters = PropertyRules.NormalizeParameters(parameters),
            Description = (description ?? "").Trim(),
        };
        lock (_gate)
        {
            RefreshIfChanged();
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
        string reader,
        IReadOnlyDictionary<string, string>? parameters,
        string? description = null)
    {
        lock (_gate)
        {
            RefreshIfChanged();
            var index = _properties.FindIndex(p => p.Id == id);
            if (index < 0)
                return null;

            var nextParameters = parameters == null
                ? _properties[index].Parameters
                : PropertyRules.NormalizeParameters(parameters);
            var updated = _properties[index].With(
                title, substances, reader, nextParameters,
                description ?? _properties[index].Description);
            _properties[index] = updated;
            Write();
            return updated;
        }
    }

    public bool Delete(string id)
    {
        lock (_gate)
        {
            RefreshIfChanged();
            var removed = _properties.RemoveAll(p => p.Id == id) > 0;
            if (removed)
                Write();
            return removed;
        }
    }

    /// <summary>Добавляет примеры, не перезаписывая существующие свойства. Возвращает число добавленных.</summary>
    public int SeedExamples(PropertyMechanics? mechanics = null)
    {
        lock (_gate)
        {
            RefreshIfChanged();
            var known = _properties.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
            var proposed = new List<GameProperty>(_properties);
            var additions = new List<GameProperty>();
            foreach (var example in PropertyCatalog.Examples)
            {
                if (!known.Add(example.Id))
                    continue;
                proposed.Add(example);
                additions.Add(example);
            }

            var errors = PropertyRules.ValidateChannelParameters(
                proposed,
                key => mechanics?.Find(key)?.Parameters);
            foreach (var example in additions)
            {
                var mechanic = mechanics?.Find(example.Reader);
                errors = errors.Concat(mechanic?.ValidateParameters(example.Parameters) ?? []).ToList();
            }

            if (errors.Count > 0)
                throw new InvalidOperationException(errors[0]);

            if (additions.Count > 0)
            {
                _properties = proposed;
                Write();
            }

            return additions.Count;
        }
    }

    /// <summary>Удаляет все свойства. Возвращает число удалённых.</summary>
    public int ClearAll()
    {
        lock (_gate)
        {
            RefreshIfChanged();
            var cleared = _properties.Count;
            if (cleared == 0)
                return 0;
            _properties = [];
            Write();
            return cleared;
        }
    }

    /// <summary>
    /// Перечитывает файл, если он изменился извне (конструкторы на 5180).
    /// Вызывается только под <see cref="_gate"/>.
    /// </summary>
    private void RefreshIfChanged()
    {
        var info = new FileInfo(_path);
        if (!info.Exists)
        {
            if (_properties.Count > 0 || _lastLength != 0)
            {
                _properties = [];
                _lastWriteUtc = default;
                _lastLength = 0;
            }

            return;
        }

        if (info.LastWriteTimeUtc == _lastWriteUtc && info.Length == _lastLength)
            return;

        _properties = Read();
        _lastWriteUtc = info.LastWriteTimeUtc;
        _lastLength = info.Length;
    }

    private void CaptureStamp()
    {
        var info = new FileInfo(_path);
        _lastWriteUtc = info.Exists ? info.LastWriteTimeUtc : default;
        _lastLength = info.Exists ? info.Length : 0;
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
            Parameters = PropertyRules.NormalizeParameters(row.Params),
            Description = row.Description ?? "",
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
            Params = p.Parameters.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal),
            Description = p.Description,
            Substances = p.Substances.ToList(),
        }).ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(body, Json));
        CaptureStamp();
    }

    private sealed class StoredBody
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string? Reader { get; set; }
        public string? Description { get; set; }
        public Dictionary<string, string>? Params { get; set; }
        public List<JsonElement>? Substances { get; set; }
    }

    private sealed class StoredProperty
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string Reader { get; set; } = "";
        public string Description { get; set; } = "";
        public Dictionary<string, string> Params { get; set; } = new(StringComparer.Ordinal);
        public List<LedgerId> Substances { get; set; } = [];
    }
}
