using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Server.Features.Materials;

/// <summary>
/// Файл игры с правками рецептов (состава) веществ.
/// Ключ — LedgerId. Нет ключа — остаётся расчётный рецепт из кода.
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
    private Dictionary<uint, RecipeOverride> _overrides = new();

    public RecipeFileStore(string path)
    {
        _path = path;
    }

    public void LoadAndApply()
    {
        lock (_gate)
        {
            _overrides = ReadFile();
            foreach (var (id, recipeOverride) in _overrides)
            {
                var inputs = recipeOverride.Inputs
                    .Select(arr => (new LedgerId(arr[0]), (ulong)arr[1]))
                    .ToList();
                RecipeRegistry.SetOverride(new LedgerId(id), inputs, recipeOverride.OutputAmount);
                // Пересчитываем traits из переопределённого рецепта
                // Используем живой реестр Default, чтобы учесть переопределённые прекурсоры
                var computed = MaterialTraitRegistry.ComputeFromPrecursorsStatic(
                    new LedgerId(id), MaterialTraitRegistry.Default);
                MaterialTraitRegistry.Default.Override(new LedgerId(id), computed);
            }
        }
    }

    public bool IsOverridden(uint ledgerId)
    {
        lock (_gate)
            return _overrides.ContainsKey(ledgerId);
    }

    public void Save(uint ledgerId, List<(LedgerId Substance, ulong Amount)> inputs, ulong outputAmount,
        MaterialTraitRegistry traitRegistry)
    {
        lock (_gate)
        {
            _overrides[ledgerId] = new RecipeOverride
            {
                Inputs = inputs.Select(i => new List<uint> { i.Substance.Value, (uint)i.Amount }).ToList(),
                OutputAmount = outputAmount,
            };
            WriteFile();
            RecipeRegistry.SetOverride(new LedgerId(ledgerId), inputs, outputAmount);
            // Пересчитываем traits из нового рецепта (с учётом переопределённых прекурсоров)
            if (traitRegistry != null)
            {
                var computed = MaterialTraitRegistry.ComputeFromPrecursorsStatic(
                    new LedgerId(ledgerId), traitRegistry);
                traitRegistry.Override(new LedgerId(ledgerId), computed);
            }
        }
    }

    public void Reset(uint ledgerId, MaterialTraitRegistry traitRegistry)
    {
        lock (_gate)
        {
            _overrides.Remove(ledgerId);
            WriteFile();
            RecipeRegistry.RemoveOverride(new LedgerId(ledgerId));
            // Восстанавливаем traits из расчётного рецепта (с учётом переопределённых прекурсоров)
            if (traitRegistry != null)
            {
                var computed = MaterialTraitRegistry.ComputeFromPrecursorsStatic(
                    new LedgerId(ledgerId), traitRegistry);
                traitRegistry.Override(new LedgerId(ledgerId), computed);
            }
        }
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
        var dir = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var raw = _overrides.ToDictionary(
            pair => pair.Key.ToString(),
            pair => pair.Value);
        File.WriteAllText(_path, JsonSerializer.Serialize(raw, Json));
    }

    private sealed class RecipeOverride
    {
        public List<List<uint>> Inputs { get; set; } = new();
        public ulong OutputAmount { get; set; }
    }
}