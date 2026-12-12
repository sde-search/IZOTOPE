using System.Text.Json;
using System.Text.Encodings.Web;
using Izotope.Core.Blueprints;

namespace Izotope.Server.Services;

/// <summary>
/// Файл игры с ручными подписями восьми осей вещества. Ключ — стабильное имя оси
/// (<c>density</c>…), значение — подпись. Нет ключа — используется дефолт <c>axisNN</c>.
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
    private Dictionary<string, string> _overrides = new(StringComparer.Ordinal);

    public TraitAxisNameFileStore(string path)
    {
        _path = path;
    }

    public void LoadAndApply()
    {
        lock (_gate)
        {
            _overrides = ReadFile();
            TraitAxisNames.ApplyOverrides(_overrides);
        }
    }

    public bool IsOverridden(string key)
    {
        lock (_gate)
            return _overrides.ContainsKey(key);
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
            _overrides[key] = value;
            WriteFile();
            TraitAxisNames.SetOverride(key, value);
        }
    }

    public void Reset(string key)
    {
        lock (_gate)
        {
            _overrides.Remove(key);
            WriteFile();
            TraitAxisNames.ResetOverride(key);
        }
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
        var dir = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        File.WriteAllText(_path, JsonSerializer.Serialize(_overrides, Json));
    }
}
