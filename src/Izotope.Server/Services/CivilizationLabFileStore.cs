using System.Text.Encodings.Web;
using System.Text.Json;
using Izotope.Core.Civilizations;

namespace Izotope.Server.Services;

/// <summary>
/// Каталог NPC-цивилизаций в файле Data/civilizations.json. Файл читают и пишут
/// конструкторы 5180/5181, поэтому перед каждым чтением сверяется метка времени и
/// размер; запись атомарная. Битый/отсутствующий файл читается как пустой список.
/// </summary>
// Issue #114: файловое хранилище лаборатории цивилизаций (без балансов вещества).
public sealed class CivilizationLabFileStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly string _path;
    private readonly object _gate = new();
    private List<CivilizationDefinition> _rows = [];
    private DateTime _lastWriteUtc;
    private long _lastLength;

    // Issue #114: путь к Data/civilizations.json; отсутствие файла не ошибка.
    public CivilizationLabFileStore(string path)
    {
        _path = path;
        _rows = Read();
        CaptureStamp();
    }

    // Issue #114: список записей с перечитыванием файла при внешнем изменении.
    public IReadOnlyList<CivilizationDefinition> List()
    {
        lock (_gate)
        {
            RefreshIfChanged();
            return _rows.ToList();
        }
    }

    // Issue #114: поиск записи по точному Id.
    public CivilizationDefinition? Find(string id)
    {
        lock (_gate)
        {
            RefreshIfChanged();
            return _rows.FirstOrDefault(row => string.Equals(row.Id, id, StringComparison.Ordinal));
        }
    }

    // Issue #114: уникальность названия без учёта регистра (себя можно исключить).
    public bool NameTaken(string name, string? excludeId = null)
    {
        var target = (name ?? string.Empty).Trim();
        if (target.Length == 0)
            return false;
        lock (_gate)
        {
            RefreshIfChanged();
            return _rows.Any(row =>
                !string.Equals(row.Id, excludeId, StringComparison.Ordinal)
                && string.Equals((row.Name ?? string.Empty).Trim(), target, StringComparison.OrdinalIgnoreCase));
        }
    }

    // Issue #114: добавление новой записи; пустой или уже занятый Id — ошибка.
    public CivilizationDefinition Add(CivilizationDefinition definition)
    {
        lock (_gate)
        {
            RefreshIfChanged();
            if (string.IsNullOrWhiteSpace(definition.Id))
                throw new InvalidOperationException("У цивилизации нет ID");
            if (_rows.Any(row => string.Equals(row.Id, definition.Id, StringComparison.Ordinal)))
                throw new InvalidOperationException("Цивилизация с таким ID уже есть");

            _rows.Add(definition);
            Write();
            return definition;
        }
    }

    // Issue #114: замена существующей записи по Id; null — запись не найдена.
    public CivilizationDefinition? Update(CivilizationDefinition definition)
    {
        lock (_gate)
        {
            RefreshIfChanged();
            var index = _rows.FindIndex(row => string.Equals(row.Id, definition.Id, StringComparison.Ordinal));
            if (index < 0)
                return null;

            _rows[index] = definition;
            Write();
            return definition;
        }
    }

    // Issue #114: удаление записи по Id; true, если запись была.
    public bool Delete(string id)
    {
        lock (_gate)
        {
            RefreshIfChanged();
            var removed = _rows.RemoveAll(row => string.Equals(row.Id, id, StringComparison.Ordinal)) > 0;
            if (removed)
                Write();
            return removed;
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

    private List<CivilizationDefinition> Read()
    {
        if (!File.Exists(_path))
            return [];
        try
        {
            var text = File.ReadAllText(_path);
            var rows = JsonSerializer.Deserialize<List<CivilizationDefinition?>>(text, Json) ?? [];
            return rows
                .Where(row => row != null)
                .Select(row => CivilizationDefinitionRules.Normalize(row!))
                .ToList();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return [];
        }
    }

    private void Write()
    {
        var json = JsonSerializer.Serialize(_rows, Json);
        AtomicFile.WriteAllText(_path, json);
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
