using System.Text.Json;
using System.Text.Encodings.Web;
using Izotope.Core.Blueprints;

namespace Izotope.Server.Services;

/// <summary>
/// Файл игры с ручными подписями восьми осей вещества. Ключ — стабильное имя оси
/// (<c>density</c>…), значение — подпись. Нет ключа — используется дефолт <c>axisNN</c>.
/// Файл читают и пишут несколько процессов, поэтому перед каждым чтением/записью
/// проверяется метка времени и размер файла.
/// </summary>
public sealed class TraitAxisNameFileStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        // Подписи кириллицей пишутся в файл как есть, а не \uXXXX.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly string _path;
    private readonly object _gate = new();
    private Dictionary<string, string> _overrides;
    private DateTime _lastWriteUtc;
    private long _lastLength;
    private bool _registryBound;

    public TraitAxisNameFileStore(string path)
    {
        _path = path;
        _overrides = ReadFile();
        CaptureStamp();
    }

    public void LoadAndApply()
    {
        lock (_gate)
        {
            _registryBound = true;
            RefreshIfChanged();
            TraitAxisNames.ApplyOverrides(_overrides);
        }
    }

    public bool IsOverridden(string key)
    {
        lock (_gate)
        {
            RefreshIfChanged();
            return _overrides.ContainsKey(key);
        }
    }

    public void Save(string key, string title)
    {
        var value = (title ?? string.Empty).Trim();
        if (!TraitAxes.IsKnown(key))
            throw new ArgumentOutOfRangeException(nameof(key), key, "Неизвестная ось вещества");

        var errors = TraitAxisNames.ValidateTitle(value);
        if (errors.Count > 0)
            throw new ArgumentException(errors[0], nameof(title));

        lock (_gate)
        {
            _registryBound = true;
            RefreshIfChanged();
            _overrides[key] = value;
            WriteFile();
            TraitAxisNames.ApplyOverrides(_overrides);
        }
    }

    public void Reset(string key)
    {
        lock (_gate)
        {
            _registryBound = true;
            RefreshIfChanged();
            _overrides.Remove(key);
            WriteFile();
            TraitAxisNames.ApplyOverrides(_overrides);
        }
    }

    /// <summary>
    /// Перечитывает файл, если он изменился извне (другой процесс). Вызывается только под <see cref="_gate"/>.
    /// </summary>
    private void RefreshIfChanged()
    {
        var info = new FileInfo(_path);
        if (!info.Exists)
        {
            if (_overrides.Count > 0 || _lastLength != 0)
            {
                _overrides = new Dictionary<string, string>(StringComparer.Ordinal);
                _lastWriteUtc = default;
                _lastLength = 0;
                if (_registryBound)
                    TraitAxisNames.ApplyOverrides(_overrides);
            }

            return;
        }

        if (info.LastWriteTimeUtc == _lastWriteUtc && info.Length == _lastLength)
            return;

        _overrides = ReadFile();
        _lastWriteUtc = info.LastWriteTimeUtc;
        _lastLength = info.Length;
        if (_registryBound)
            TraitAxisNames.ApplyOverrides(_overrides);
    }

    private void CaptureStamp()
    {
        var info = new FileInfo(_path);
        _lastWriteUtc = info.Exists ? info.LastWriteTimeUtc : default;
        _lastLength = info.Exists ? info.Length : 0;
    }

    private Dictionary<string, string> ReadFile()
    {
        if (!File.Exists(_path))
            return new Dictionary<string, string>(StringComparer.Ordinal);

        var raw = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(_path), Json)
            ?? new Dictionary<string, string>();
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in raw)
        {
            if (!TraitAxes.IsKnown(key))
                continue;
            if (TraitAxisNames.ValidateTitle(value).Count > 0)
                continue;
            result[key] = value.Trim();
        }

        return result;
    }

    private void WriteFile()
    {
        AtomicFile.WriteAllText(_path, JsonSerializer.Serialize(_overrides, Json));
        CaptureStamp();
    }
}
