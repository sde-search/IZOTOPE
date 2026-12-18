using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Server.Services;

namespace Izotope.Server.Features.Materials;

/// <summary>
/// Файл игры с правками характеристик. Ключ — LedgerId. Нет ключа — остаётся расчётное значение.
/// Файл читают и пишут несколько процессов (игровой сервер и конструкторы), поэтому
/// перед каждым чтением/записью проверяется метка времени и размер файла.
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
    private Dictionary<uint, MaterialTraits> _overrides;
    private DateTime _lastWriteUtc;
    private long _lastLength;
    private MaterialTraitRegistry? _live;
    private MaterialTraitRegistry? _appliedLive;
    private HashSet<uint> _appliedIds = new();

    public MaterialTraitFileStore(string path)
    {
        _path = path;
        _overrides = ReadFile();
        CaptureStamp();
    }

    public void LoadAndApply(MaterialTraitRegistry live)
    {
        lock (_gate)
        {
            _live = live;
            RefreshIfChanged();
            ApplyToLive();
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

    public void Save(uint ledgerId, MaterialTraits traits, MaterialTraits baseline, MaterialTraitRegistry live)
    {
        lock (_gate)
        {
            _live = live;
            RefreshIfChanged();
            if (traits == baseline)
                _overrides.Remove(ledgerId);
            else
                _overrides[ledgerId] = traits;

            WriteFile();
            ApplyToLive();
            live.Override(new Izotope.Core.Constants.LedgerId(ledgerId), traits);
        }
    }

    public void Reset(uint ledgerId, MaterialTraits baseline, MaterialTraitRegistry live)
    {
        lock (_gate)
        {
            _live = live;
            RefreshIfChanged();
            _overrides.Remove(ledgerId);
            WriteFile();
            ApplyToLive();
            live.Override(new Izotope.Core.Constants.LedgerId(ledgerId), baseline);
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
                _overrides = new Dictionary<uint, MaterialTraits>();
                _lastWriteUtc = default;
                _lastLength = 0;
                ApplyToLive();
            }

            return;
        }

        if (info.LastWriteTimeUtc == _lastWriteUtc && info.Length == _lastLength)
            return;

        _overrides = ReadFile();
        _lastWriteUtc = info.LastWriteTimeUtc;
        _lastLength = info.Length;
        ApplyToLive();
    }

    /// <summary>
    /// Применяет текущий снимок к живому реестру: удалённые из файла записи возвращаются к baseline.
    /// </summary>
    private void ApplyToLive()
    {
        var live = _live;
        if (live == null)
            return;

        if (!ReferenceEquals(live, _appliedLive))
        {
            _appliedLive = live;
            _appliedIds.Clear();
        }

        foreach (var id in _appliedIds)
        {
            if (_overrides.ContainsKey(id))
                continue;
            var ledgerId = new Izotope.Core.Constants.LedgerId(id);
            live.Override(ledgerId, MaterialTraitRegistry.Baseline.GetTraits(ledgerId));
        }

        foreach (var (id, traits) in _overrides)
            live.Override(new Izotope.Core.Constants.LedgerId(id), traits);

        _appliedIds = _overrides.Keys.ToHashSet();
    }

    private void CaptureStamp()
    {
        var info = new FileInfo(_path);
        _lastWriteUtc = info.Exists ? info.LastWriteTimeUtc : default;
        _lastLength = info.Exists ? info.Length : 0;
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
        AtomicFile.WriteAllText(_path, JsonSerializer.Serialize(raw, Json));
        CaptureStamp();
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
