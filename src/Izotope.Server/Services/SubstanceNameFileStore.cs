using System.Text.Json;
using Izotope.Core.Constants;

namespace Izotope.Server.Services;

/// <summary>
/// Файл игры с ручными именами веществ. Ключ — LedgerId, значение — часть имени
/// без тирового префикса. Нет ключа — используется дефолт <c>T{tier}_{slug}{NN}</c>.
/// </summary>
public sealed class SubstanceNameFileStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
    };

    private readonly string _path;
    private readonly object _gate = new();
    private Dictionary<uint, string> _overrides = new();

    public SubstanceNameFileStore(string path)
    {
        _path = path;
    }

    public void LoadAndApply()
    {
        lock (_gate)
        {
            _overrides = ReadFile();
            SubstanceNames.ApplyOverrides(_overrides);
        }
    }

    public bool IsOverridden(uint ledgerId)
    {
        lock (_gate)
            return _overrides.ContainsKey(ledgerId);
    }

    public void Save(uint ledgerId, string editablePart)
    {
        lock (_gate)
        {
            _overrides[ledgerId] = editablePart;
            WriteFile();
            SubstanceNames.SetOverride(new LedgerId(ledgerId), editablePart);
        }
    }

    public void Reset(uint ledgerId)
    {
        lock (_gate)
        {
            _overrides.Remove(ledgerId);
            WriteFile();
            SubstanceNames.ResetOverride(new LedgerId(ledgerId));
        }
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
        var dir = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var raw = _overrides.ToDictionary(pair => pair.Key.ToString(), pair => pair.Value);
        File.WriteAllText(_path, JsonSerializer.Serialize(raw, Json));
    }
}
