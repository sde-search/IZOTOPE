using System.Text.Json;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Services;

/// <summary>
/// Лабораторные чертежи в файле игры. Игровой сервер читает его при старте.
/// </summary>
public sealed class LabBlueprintFileStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    private readonly string _path;
    private readonly object _gate = new();
    private List<StoredCustomBlueprint> _rows = [];

    public LabBlueprintFileStore(string path)
    {
        _path = path;
        _rows = Read();
    }

    public IReadOnlyList<StoredCustomBlueprint> List()
    {
        lock (_gate) return _rows.ToList();
    }

    public StoredCustomBlueprint? Find(string blueprintId)
    {
        lock (_gate) return _rows.FirstOrDefault(r => r.BlueprintId == blueprintId);
    }

    public void Upsert(StoredCustomBlueprint row)
    {
        lock (_gate)
        {
            _rows.RemoveAll(r => r.BlueprintId == row.BlueprintId);
            _rows.Add(row);
            Write();
        }
    }

    public bool Delete(string blueprintId)
    {
        lock (_gate)
        {
            var removed = _rows.RemoveAll(r => r.BlueprintId == blueprintId) > 0;
            if (removed)
                Write();
            return removed;
        }
    }

    public void ImportMissing(IEnumerable<StoredCustomBlueprint> rows)
    {
        lock (_gate)
        {
            var known = _rows.Select(r => r.BlueprintId).ToHashSet(StringComparer.Ordinal);
            var added = false;
            foreach (var row in rows)
            {
                if (!known.Add(row.BlueprintId))
                    continue;
                _rows.Add(row);
                added = true;
            }

            if (added)
                Write();
        }
    }

    private List<StoredCustomBlueprint> Read()
    {
        if (!File.Exists(_path))
            return [];
        return JsonSerializer.Deserialize<List<StoredCustomBlueprint>>(File.ReadAllText(_path), Json) ?? [];
    }

    private void Write()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(_rows, Json));
    }
}
