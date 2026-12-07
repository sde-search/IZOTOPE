using System.Text.Json;
using Izotope.Core.Blueprints;

namespace Izotope.Server.Services;

/// <summary>Черновики свойств в файле игры. Встроенные свойства сюда не пишутся.</summary>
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

    public PropertyFileStore(string path)
    {
        _path = path;
        _drafts = Read();
    }

    public IReadOnlyList<GameProperty> Drafts
    {
        get { lock (_gate) return _drafts.ToList(); }
    }

    public IReadOnlyDictionary<string, GameProperty> Catalog()
    {
        var map = PropertyCatalog.BuiltIn.ToDictionary(p => p.Id, StringComparer.Ordinal);
        lock (_gate)
        {
            foreach (var draft in _drafts)
                map[draft.Id] = draft;
        }

        return map;
    }

    public GameProperty Add(string title, IReadOnlyList<PropertyAxisRule> axes)
    {
        var draft = new GameProperty
        {
            Id = PropertyId.FromTitle(title),
            Title = title.Trim(),
            Axes = axes.ToList(),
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

    public GameProperty? Update(string id, string title, IReadOnlyList<PropertyAxisRule> axes)
    {
        lock (_gate)
        {
            var index = _drafts.FindIndex(p => p.Id == id);
            if (index < 0)
                return null;
            var draft = new GameProperty
            {
                Id = id,
                Title = title.Trim(),
                Axes = axes.ToList(),
                Reader = "",
                BuiltIn = false,
            };
            _drafts[index] = draft;
            Write();
            return draft;
        }
    }

    public bool Delete(string id)
    {
        lock (_gate)
        {
            var removed = _drafts.RemoveAll(p => p.Id == id) > 0;
            if (removed)
                Write();
            return removed;
        }
    }

    private List<GameProperty> Read()
    {
        if (!File.Exists(_path))
            return [];
        var body = JsonSerializer.Deserialize<List<DraftBody>>(File.ReadAllText(_path), Json);
        return body?
            .Where(p => PropertyId.IsDraftId(p.Id))
            .Select(p => new GameProperty
            {
                Id = p.Id,
                Title = p.Title,
                Axes = (p.Axes ?? []).Select(a => new PropertyAxisRule(a.Axis, a.Invert)).ToList(),
                Reader = "",
                BuiltIn = false,
            })
            .ToList() ?? [];
    }

    private void Write()
    {
        var body = _drafts.Select(p => new DraftBody
        {
            Id = p.Id,
            Title = p.Title,
            Axes = p.Axes.Select(a => new AxisBody { Axis = a.Axis, Invert = a.Invert }).ToList(),
        }).ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(body, Json));
    }

    private sealed class DraftBody
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public List<AxisBody>? Axes { get; set; }
    }

    private sealed class AxisBody
    {
        public string Axis { get; set; } = "";
        public bool Invert { get; set; }
    }
}
