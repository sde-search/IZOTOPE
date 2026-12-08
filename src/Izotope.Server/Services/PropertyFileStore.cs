using System.Text.Json;
using Izotope.Core.Blueprints;

namespace Izotope.Server.Services;

/// <summary>
/// Свойства в файле игры: новые черновики и правки встроенных карточек.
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
                    map[edited.Id] = builtIn.WithDependencies(edited.Title, edited.Axes, edited.StarterWeights, edited.Mode, edited.Threshold);
            }

            foreach (var draft in _drafts)
                map[draft.Id] = draft;
        }

        return map;
    }

    public GameProperty Add(
        string title,
        IReadOnlyList<PropertyAxisRule> axes,
        IReadOnlyList<PropertyWeight> weights,
        string mode = "ratio",
        int threshold = 0)
    {
        var draft = new GameProperty
        {
            Id = PropertyId.FromTitle(title),
            Title = title.Trim(),
            Axes = axes.ToList(),
            Reader = "",
            Mode = mode,
            Threshold = threshold,
            BuiltIn = false,
            StarterWeights = weights.ToList(),
        };
        lock (_gate)
        {
            _drafts.RemoveAll(p => p.Id == draft.Id);
            _drafts.Add(draft);
            Write();
        }

        return draft;
    }

    public GameProperty? Update(
        string id,
        string title,
        IReadOnlyList<PropertyAxisRule> axes,
        IReadOnlyList<PropertyWeight> weights,
        string mode = "ratio",
        int threshold = 0)
    {
        var builtIn = PropertyCatalog.BuiltIn.FirstOrDefault(p => p.Id == id);
        if (builtIn != null)
            return SaveOverride(builtIn, title, axes, weights, mode, threshold);

        lock (_gate)
        {
            var index = _drafts.FindIndex(p => p.Id == id);
            if (index < 0)
                return null;
            var draft = _drafts[index].WithDependencies(title, axes, weights, mode, threshold);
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
        IReadOnlyList<PropertyAxisRule> axes,
        IReadOnlyList<PropertyWeight> weights,
        string mode,
        int threshold)
    {
        var saved = builtIn.WithDependencies(title, axes, weights, mode, threshold);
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
            Axes = (row.Axes ?? []).Select(a => new PropertyAxisRule(a.Axis, a.Invert)).ToList(),
            Reader = "",
            Mode = string.IsNullOrWhiteSpace(row.Mode) ? "ratio" : row.Mode,
            Threshold = row.Threshold,
            BuiltIn = !PropertyId.IsDraftId(row.Id),
            StarterWeights = (row.Weights ?? []).Select(w => new PropertyWeight(w.Axis, w.Weight)).ToList(),
        };
    }

    private void Write()
    {
        var body = _overrides.Concat(_drafts).Select(p => new DraftBody
        {
            Id = p.Id,
            Title = p.Title,
            Mode = p.Mode,
            Threshold = p.Threshold,
            Axes = p.Axes.Select(a => new AxisBody { Axis = a.Axis, Invert = a.Invert }).ToList(),
            Weights = p.StarterWeights.Select(w => new WeightBody { Axis = w.Axis, Weight = w.Weight }).ToList(),
        }).ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(body, Json));
    }

    private sealed class DraftBody
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string Mode { get; set; } = "ratio";
        public int Threshold { get; set; }
        public List<AxisBody>? Axes { get; set; }
        public List<WeightBody>? Weights { get; set; }
    }

    private sealed class AxisBody
    {
        public string Axis { get; set; } = "";
        public bool Invert { get; set; }
    }

    private sealed class WeightBody
    {
        public string Axis { get; set; } = "";
        public int Weight { get; set; }
    }
}
