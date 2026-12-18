using System.Text.Json;
using Izotope.Core.Constants;

namespace Izotope.Server.Services;

/// <summary>
/// Файл игры с ручными именами веществ. Ключ — LedgerId, значение — часть имени
/// без тирового префикса. Нет ключа — используется дефолт <c>T{tier}_{slug}{NN}</c>.
/// Файл читают и пишут несколько процессов, поэтому перед каждым чтением/записью
/// проверяется метка времени и размер файла.
/// </summary>
public sealed class SubstanceNameFileStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
    };

    private readonly string _path;
    private readonly object _gate = new();
    private Dictionary<uint, string> _overrides;
    private DateTime _lastWriteUtc;
    private long _lastLength;
    private bool _registryBound;

    public SubstanceNameFileStore(string path)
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
            SubstanceNames.ApplyOverrides(_overrides);
        }
    }

    public bool IsOverridden(uint ledgerId)
    {
        lock (_gate)
        {
            RefreshIfChanged();
            return _overrides.ContainsKey(ledgerId);
        }
    }

    public void Save(uint ledgerId, string editablePart)
    {
        lock (_gate)
        {
            _registryBound = true;
            RefreshIfChanged();
            _overrides[ledgerId] = editablePart;
            WriteFile();
            SubstanceNames.ApplyOverrides(_overrides);
        }
    }

    public void Reset(uint ledgerId)
    {
        lock (_gate)
        {
            _registryBound = true;
            RefreshIfChanged();
            _overrides.Remove(ledgerId);
            WriteFile();
            SubstanceNames.ApplyOverrides(_overrides);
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
                _overrides = new Dictionary<uint, string>();
                _lastWriteUtc = default;
                _lastLength = 0;
                if (_registryBound)
                    SubstanceNames.ApplyOverrides(_overrides);
            }

            return;
        }

        if (info.LastWriteTimeUtc == _lastWriteUtc && info.Length == _lastLength)
            return;

        _overrides = ReadFile();
        _lastWriteUtc = info.LastWriteTimeUtc;
        _lastLength = info.Length;
        if (_registryBound)
            SubstanceNames.ApplyOverrides(_overrides);
    }

    private void CaptureStamp()
    {
        var info = new FileInfo(_path);
        _lastWriteUtc = info.Exists ? info.LastWriteTimeUtc : default;
        _lastLength = info.Exists ? info.Length : 0;
    }

    private Dictionary<uint, string> ReadFile()
    {
        if (!File.Exists(_path))
            return new Dictionary<uint, string>();

        var raw = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(_path), Json)
            ?? new Dictionary<string, string>();
        var result = new Dictionary<uint, string>();
        foreach (var (key, value) in raw)
        {
            if (!uint.TryParse(key, out var ledgerId) || string.IsNullOrWhiteSpace(value))
                continue;
            if (SubstanceNames.TierOf(new LedgerId(ledgerId)) < 0)
                continue;
            if (SubstanceNames.ValidateEditableName(value).Count > 0)
                continue;
            result[ledgerId] = value;
        }

        return result;
    }

    private void WriteFile()
    {
        var raw = _overrides.ToDictionary(pair => pair.Key.ToString(), pair => pair.Value);
        AtomicFile.WriteAllText(_path, JsonSerializer.Serialize(raw, Json));
        CaptureStamp();
    }
}
