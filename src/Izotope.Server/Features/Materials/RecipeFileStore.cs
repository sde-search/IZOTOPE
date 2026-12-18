using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Server.Services;

namespace Izotope.Server.Features.Materials;

/// <summary>
/// Файл игры с правками рецептов (состава) веществ.
/// Ключ — LedgerId. Нет ключа — остаётся расчётный рецепт из кода.
/// Файл читают и пишут несколько процессов, поэтому перед каждым чтением/записью
/// проверяется метка времени и размер файла.
/// </summary>
public sealed class RecipeFileStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    private readonly string _path;
    private readonly object _gate = new();
    private Dictionary<uint, RecipeOverride> _overrides;
    private DateTime _lastWriteUtc;
    private long _lastLength;
    private MaterialTraitRegistry? _traitRegistry;
    private bool _registryBound;
    private HashSet<uint> _appliedIds = new();

    public RecipeFileStore(string path)
    {
        _path = path;
        _overrides = ReadFile();
        CaptureStamp();
    }

    public void LoadAndApply()
    {
        lock (_gate)
        {
            _traitRegistry = MaterialTraitRegistry.Default;
            _registryBound = true;
            RefreshIfChanged();
            ApplyAllToRegistry();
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

    public void Save(uint ledgerId, List<(LedgerId Substance, ulong Amount)> inputs, ulong outputAmount,
        MaterialTraitRegistry traitRegistry)
    {
        lock (_gate)
        {
            BindRegistry(traitRegistry);
            RefreshIfChanged();
            _overrides[ledgerId] = new RecipeOverride
            {
                Inputs = inputs.Select(i => new List<uint> { i.Substance.Value, (uint)i.Amount }).ToList(),
                OutputAmount = outputAmount,
            };
            WriteFile();
            ApplyRecipe(ledgerId);
        }
    }

    public void Reset(uint ledgerId, MaterialTraitRegistry traitRegistry)
    {
        lock (_gate)
        {
            BindRegistry(traitRegistry);
            RefreshIfChanged();
            _overrides.Remove(ledgerId);
            WriteFile();
            RecipeRegistry.RemoveOverride(new LedgerId(ledgerId));
            RecomputeTraits(ledgerId);
            _appliedIds.Remove(ledgerId);
        }
    }

    private void BindRegistry(MaterialTraitRegistry? traitRegistry)
    {
        _traitRegistry = traitRegistry ?? _traitRegistry ?? MaterialTraitRegistry.Default;
        if (_registryBound)
            return;
        _registryBound = true;
        ApplyAllToRegistry();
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
                _overrides = new Dictionary<uint, RecipeOverride>();
                _lastWriteUtc = default;
                _lastLength = 0;
                ApplyDiffToRegistry(new Dictionary<uint, RecipeOverride>());
            }

            return;
        }

        if (info.LastWriteTimeUtc == _lastWriteUtc && info.Length == _lastLength)
            return;

        var previous = _overrides;
        _overrides = ReadFile();
        _lastWriteUtc = info.LastWriteTimeUtc;
        _lastLength = info.Length;
        ApplyDiffToRegistry(previous);
    }

    private void ApplyAllToRegistry()
    {
        if (!_registryBound)
            return;

        foreach (var id in _appliedIds)
        {
            if (_overrides.ContainsKey(id))
                continue;
            RecipeRegistry.RemoveOverride(new LedgerId(id));
            RecomputeTraits(id);
        }

        foreach (var (id, current) in _overrides)
        {
            RecipeRegistry.SetOverride(
                new LedgerId(id),
                current.Inputs.Select(arr => (new LedgerId(arr[0]), (ulong)arr[1])).ToList(),
                current.OutputAmount);
            RecomputeTraits(id);
        }

        _appliedIds = _overrides.Keys.ToHashSet();
    }

    /// <summary>
    /// Применяет разницу между прежним и текущим снимком к RecipeRegistry и пересчитывает
    /// traits только затронутых рецептов, не затирая traits остальных веществ.
    /// </summary>
    private void ApplyDiffToRegistry(Dictionary<uint, RecipeOverride> previous)
    {
        if (!_registryBound)
            return;

        foreach (var id in _appliedIds)
        {
            if (_overrides.ContainsKey(id))
                continue;
            RecipeRegistry.RemoveOverride(new LedgerId(id));
            RecomputeTraits(id);
        }

        foreach (var (id, current) in _overrides)
        {
            if (previous.TryGetValue(id, out var old) && SameRecipe(old, current))
            {
                _appliedIds.Add(id);
                continue;
            }

            RecipeRegistry.SetOverride(
                new LedgerId(id),
                current.Inputs.Select(arr => (new LedgerId(arr[0]), (ulong)arr[1])).ToList(),
                current.OutputAmount);
            RecomputeTraits(id);
            _appliedIds.Add(id);
        }

        foreach (var id in previous.Keys)
        {
            if (!_overrides.ContainsKey(id))
                _appliedIds.Remove(id);
        }
    }

    private void ApplyRecipe(uint ledgerId)
    {
        if (!_registryBound)
            return;

        var current = _overrides[ledgerId];
        RecipeRegistry.SetOverride(
            new LedgerId(ledgerId),
            current.Inputs.Select(arr => (new LedgerId(arr[0]), (ulong)arr[1])).ToList(),
            current.OutputAmount);
        RecomputeTraits(ledgerId);
        _appliedIds.Add(ledgerId);
    }

    private void RecomputeTraits(uint ledgerId)
    {
        var traitRegistry = _traitRegistry ?? MaterialTraitRegistry.Default;
        var computed = MaterialTraitRegistry.ComputeFromPrecursorsStatic(
            new LedgerId(ledgerId), traitRegistry);
        traitRegistry.Override(new LedgerId(ledgerId), computed);
    }

    private static bool SameRecipe(RecipeOverride left, RecipeOverride right)
    {
        if (left.OutputAmount != right.OutputAmount)
            return false;
        if (left.Inputs.Count != right.Inputs.Count)
            return false;
        for (var i = 0; i < left.Inputs.Count; i++)
        {
            if (!left.Inputs[i].SequenceEqual(right.Inputs[i]))
                return false;
        }

        return true;
    }

    private void CaptureStamp()
    {
        var info = new FileInfo(_path);
        _lastWriteUtc = info.Exists ? info.LastWriteTimeUtc : default;
        _lastLength = info.Exists ? info.Length : 0;
    }

    private Dictionary<uint, RecipeOverride> ReadFile()
    {
        if (!File.Exists(_path))
            return new Dictionary<uint, RecipeOverride>();

        var raw = JsonSerializer.Deserialize<Dictionary<string, RecipeOverride>>(File.ReadAllText(_path), Json)
            ?? new Dictionary<string, RecipeOverride>();
        var result = new Dictionary<uint, RecipeOverride>();
        foreach (var (key, val) in raw)
        {
            if (uint.TryParse(key, out var id) && val != null && val.Inputs != null)
                result[id] = val;
        }

        return result;
    }

    private void WriteFile()
    {
        var raw = _overrides.ToDictionary(
            pair => pair.Key.ToString(),
            pair => pair.Value);
        AtomicFile.WriteAllText(_path, JsonSerializer.Serialize(raw, Json));
        CaptureStamp();
    }

    private sealed class RecipeOverride
    {
        public List<List<uint>> Inputs { get; set; } = new();
        public ulong OutputAmount { get; set; }
    }
}
