using System.Text.Json;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Services;

/// <summary>
/// Лабораторные чертежи в файле игры. Файл читают и пишут конструкторы на 5180,
/// поэтому перед каждым чтением проверяется метка времени и размер файла.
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
    private DateTime _lastWriteUtc;
    private long _lastLength;

    public LabBlueprintFileStore(string path)
    {
        _path = path;
        _rows = Read();
        CaptureStamp();
    }

    public IReadOnlyList<StoredCustomBlueprint> List()
    {
        lock (_gate)
        {
            RefreshIfChanged();
            return _rows.ToList();
        }
    }

    public StoredCustomBlueprint? Find(string blueprintId)
    {
        lock (_gate)
        {
            RefreshIfChanged();
            return _rows.FirstOrDefault(r => r.BlueprintId == blueprintId);
        }
    }

    public void Upsert(StoredCustomBlueprint row)
    {
        lock (_gate)
        {
            RefreshIfChanged();
            _rows.RemoveAll(r => r.BlueprintId == row.BlueprintId);
            _rows.Add(row);
            Write();
        }
    }

    public bool Delete(string blueprintId)
    {
        lock (_gate)
        {
            RefreshIfChanged();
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
            RefreshIfChanged();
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

    /// <summary>
    /// Перечитывает файл, если он изменился извне (конструкторы на 5180).
    /// Вызывается только под <see cref="_gate"/>.
    /// </summary>
    private void RefreshIfChanged()
    {
        var info = new FileInfo(_path);
        if (!info.Exists)
        {
            if (_rows.Count > 0 || _lastLength != 0)
            {
                _rows = [];
                _lastWriteUtc = default;
                _lastLength = 0;
            }

            return;
        }

        if (info.LastWriteTimeUtc == _lastWriteUtc && info.Length == _lastLength)
            return;

        _rows = Read();
        _lastWriteUtc = info.LastWriteTimeUtc;
        _lastLength = info.Length;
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
        CaptureStamp();
    }

    private void CaptureStamp()
    {
        var info = new FileInfo(_path);
        if (!info.Exists)
        {
            _lastWriteUtc = default;
            _lastLength = 0;
            return;
        }

        _lastWriteUtc = info.LastWriteTimeUtc;
        _lastLength = info.Length;
    }
}
