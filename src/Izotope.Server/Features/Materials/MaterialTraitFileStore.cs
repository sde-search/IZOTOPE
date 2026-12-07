using System.Text.Json;
using Izotope.Core.Blueprints;

namespace Izotope.Server.Features.Materials;

/// <summary>
/// Файл игры с правками характеристик. Ключ — LedgerId. Нет ключа — остаётся расчётное значение.
/// </summary>
public sealed class MaterialTraitFileStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    private readonly string _path;
    private readonly object _gate = new();
    private Dictionary<uint, MaterialTraits> _overrides = new();

    public MaterialTraitFileStore(string path)
    {
        _path = path;
    }

    public void LoadAndApply(MaterialTraitRegistry live)
    {
        lock (_gate)
        {
            _overrides = ReadFile();
            foreach (var (id, traits) in _overrides)
                live.Override(new Izotope.Core.Constants.LedgerId(id), traits);
        }
    }

    public bool IsOverridden(uint ledgerId)
    {
        lock (_gate)
            return _overrides.ContainsKey(ledgerId);
    }

    public void Save(uint ledgerId, MaterialTraits traits, MaterialTraits baseline, MaterialTraitRegistry live)
    {
        lock (_gate)
        {
            if (traits == baseline)
                _overrides.Remove(ledgerId);
            else
                _overrides[ledgerId] = traits;

            WriteFile();
            live.Override(new Izotope.Core.Constants.LedgerId(ledgerId), traits);
        }
    }

    public void Reset(uint ledgerId, MaterialTraits baseline, MaterialTraitRegistry live)
    {
        lock (_gate)
        {
            _overrides.Remove(ledgerId);
            WriteFile();
            live.Override(new Izotope.Core.Constants.LedgerId(ledgerId), baseline);
        }
    }

    private Dictionary<uint, MaterialTraits> ReadFile()
    {
        if (!File.Exists(_path))
            return new Dictionary<uint, MaterialTraits>();

        var raw = JsonSerializer.Deserialize<Dictionary<string, TraitBody>>(File.ReadAllText(_path), Json)
            ?? new Dictionary<string, TraitBody>();
        var result = new Dictionary<uint, MaterialTraits>();
        foreach (var (key, body) in raw)
        {
            if (!uint.TryParse(key, out var id) || body == null)
                continue;
            if (!MaterialTraitMath.TryCreate(
                    body.Density, body.Conductivity, body.ThermalResistance, body.Shielding,
                    body.EnergyOutput, body.QuantumFactor, body.BioCompatibility, body.DecayPower,
                    out var traits, out _))
                continue;
            result[id] = traits;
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
            pair => new TraitBody
            {
                Density = pair.Value.Density,
                Conductivity = pair.Value.Conductivity,
                ThermalResistance = pair.Value.ThermalResistance,
                Shielding = pair.Value.Shielding,
                EnergyOutput = pair.Value.EnergyOutput,
                QuantumFactor = pair.Value.QuantumFactor,
                BioCompatibility = pair.Value.BioCompatibility,
                DecayPower = pair.Value.DecayPower,
            });
        File.WriteAllText(_path, JsonSerializer.Serialize(raw, Json));
    }

    private sealed class TraitBody
    {
        public long Density { get; set; }
        public long Conductivity { get; set; }
        public long ThermalResistance { get; set; }
        public long Shielding { get; set; }
        public long EnergyOutput { get; set; }
        public long QuantumFactor { get; set; }
        public long BioCompatibility { get; set; }
        public long DecayPower { get; set; }
    }
}
