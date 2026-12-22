using System.Text.Json;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Genesis;

/// <summary>
/// Модель конфигурации генерации мира из genesis_config.json.
/// </summary>
public sealed partial class GenesisConfig
{
    public int Seed { get; init; } = 42;

    /// <summary>Бюджет каждого прекурсора (LedgerId → количество).</summary>
    public Dictionary<string, string> PrecursorBudgets { get; init; } = new();

    /// <summary>Стартовый запас Протия в баке корабля.</summary>
    public string StarterShipProtium { get; init; } = "10000";

    public WorldConfig World { get; init; } = new();
    public PerlinNoiseConfig PerlinNoise { get; init; } = new();
    public StarGenerationConfig StarGeneration { get; init; } = new();
    public PlanetGenerationConfig PlanetGeneration { get; init; } = new();
    public PlayerShipConfig PlayerShip { get; init; } = new();
    public SpiralGalaxyConfig SpiralGalaxy { get; init; } = new();

    /// <summary>Массы сущностей по шаблону.</summary>
    public Dictionary<string, string> EntityMasses { get; init; } = new();

    /// <summary>Суммарные массы сред Яруса 3 (LedgerId 315..322 → кванты).</summary>
    public Dictionary<string, string> EnvironmentMasses { get; init; } = new();

    /// <summary>Экземпляры чертежей для рождения мира. Пусто — старый путь по шаблонам.</summary>
    public List<SpawnConfig> Spawn { get; init; } = [];

    public static GenesisConfig Load(string path)
    {
        var json = File.ReadAllText(path);
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var config = JsonSerializer.Deserialize<GenesisConfig>(json, options) ??
               throw new InvalidOperationException("Failed to parse genesis config");
        config.ApplyCanonicalMasses();
        return config;
    }

    /// <summary>
    /// Единый источник масс тел — spawn[].mass и playerShip.mass.
    /// Legacy entityMasses (если остался в старом файле) проверяется на согласованность и дополняется.
    /// </summary>
    private void ApplyCanonicalMasses()
    {
        var derived = DeriveEntityMasses();
        foreach (var (key, value) in EntityMasses)
        {
            if (!UInt128.TryParse(value, out var parsed) || parsed == UInt128.Zero)
                throw new InvalidOperationException($"genesis_config: entityMasses['{key}']='{value}' — некорректная масса.");
            if (derived.TryGetValue(key, out var expected)
                && parsed != UInt128.Parse(expected))
            {
                throw new InvalidOperationException(
                    $"genesis_config: entityMasses['{key}']={value} расходится с массой {expected} из spawn/playerShip.");
            }
        }

        foreach (var (key, value) in derived)
            EntityMasses[key] = value;
    }

    /// <summary>Массы, выведенные из spawn[].mass и playerShip.mass.</summary>
    public IReadOnlyDictionary<string, string> DeriveEntityMasses() =>
        DeriveEntityMasses(Spawn, PlayerShip);

    private static IReadOnlyDictionary<string, string> DeriveEntityMasses(
        IReadOnlyList<SpawnConfig> spawn,
        PlayerShipConfig playerShip)
    {
        var stars = new HashSet<string>(StringComparer.Ordinal);
        var planets = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in spawn)
        {
            var mass = NormalizeMass(entry.Mass, $"spawn '{entry.BlueprintId}' ({entry.Placement})");
            if (string.Equals(entry.Placement, "star", StringComparison.Ordinal))
                stars.Add(mass);
            else if (string.Equals(entry.Placement, "planet", StringComparison.Ordinal))
                planets.Add(mass);
        }

        if (stars.Count > 1)
            throw new InvalidOperationException(
                $"genesis_config: spawn с placement=star имеют разные массы: {string.Join(", ", stars)}.");
        if (planets.Count > 1)
            throw new InvalidOperationException(
                $"genesis_config: spawn с placement=planet имеют разные массы: {string.Join(", ", planets)}.");

        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (stars.Count == 1)
            result[EntityTemplates.Star] = stars.Single();
        if (planets.Count == 1)
        {
            var planetMass = planets.Single();
            result[EntityTemplates.Planet] = planetMass;
            result[EntityTemplates.RockyPlanet] = planetMass;
            result[EntityTemplates.GasPlanet] = planetMass;
        }

        if (!string.IsNullOrWhiteSpace(playerShip.Mass))
            result[EntityTemplates.PlayerShip] = NormalizeMass(playerShip.Mass, "playerShip.mass");
        return result;
    }

    private static string NormalizeMass(string? raw, string scope)
    {
        if (!UInt128.TryParse(raw?.Trim(), out var mass) || mass == UInt128.Zero)
            throw new InvalidOperationException(
                $"genesis_config: {scope}: некорректная или отсутствующая масса '{raw}'.");
        return mass.ToString();
    }

    /// <summary>Возвращает бюджет прекурсора как UInt128 (0, если не задан или "auto").</summary>
    public UInt128 GetPrecursorBudget(LedgerId ledger)
    {
        var key = ledger.Value.ToString();
        if (PrecursorBudgets.TryGetValue(key, out var str)
            && !string.Equals(str, "auto", StringComparison.OrdinalIgnoreCase))
            return UInt128.Parse(str);
        return UInt128.Zero;
    }

    /// <summary>Свободный стартовый груз кораблей игрока и агента из playerShip.cargo.</summary>
    public IReadOnlyDictionary<LedgerId, UInt128> GetPlayerShipCargo()
    {
        var result = new Dictionary<LedgerId, UInt128>();
        foreach (var (key, value) in PlayerShip.Cargo)
        {
            if (!uint.TryParse(key, out var ledgerId)
                || !SubstanceLedgers.AllSubstances.Any(id => id.Value == ledgerId))
                throw new InvalidOperationException($"playerShip.cargo: неизвестное вещество '{key}'.");
            if (!UInt128.TryParse(value, out var amount) || amount == UInt128.Zero)
                throw new InvalidOperationException($"playerShip.cargo: некорректное количество {key}={value}.");
            var ledger = new LedgerId(ledgerId);
            var batch = RecipeRegistry.GetExactBatch(ledger).BatchSize;
            if (amount % batch != UInt128.Zero)
                throw new InvalidOperationException(
                    $"playerShip.cargo: количество {key}={value} не кратно партии рецепта {batch} — остаток уйдёт в энтропию.");
            result[ledger] = result.GetValueOrDefault(ledger) + amount;
        }
        return result;
    }

    /// <summary>Возвращает массу шаблона как UInt128.</summary>
    public UInt128 GetEntityMass(string templateName)
    {
        if (EntityMasses.TryGetValue(templateName, out var str))
            return UInt128.Parse(str);
        var derived = DeriveEntityMasses();
        if (derived.TryGetValue(templateName, out str))
            return UInt128.Parse(str);
        return UInt128.Zero;
    }

    /// <summary>Возвращает массу среды Яруса 3 (315..322) как UInt128.</summary>
    public UInt128 GetEnvironmentMass(LedgerId ledger)
    {
        var key = ledger.Value.ToString();
        if (EnvironmentMasses.TryGetValue(key, out var str))
            return UInt128.Parse(str);
        return UInt128.Zero;
    }

    public sealed class SpawnConfig
    {
        public string BlueprintId { get; init; } = "";
        public int Count { get; init; }
        public string Mass { get; init; } = "0";
        public string Placement { get; init; } = "random";
    }

    public sealed class WorldConfig
    {
        public long MinX { get; init; } = -500_000;
        public long MaxX { get; init; } = 500_000;
        public long MinY { get; init; } = -500_000;
        public long MaxY { get; init; } = 500_000;
    }

    public sealed class PerlinNoiseConfig
    {
        public long Scale { get; init; } = 120_000;
        public int Octaves { get; init; } = 3;
        public int Persistence { get; init; } = 50;
        public int ClusterThreshold { get; init; } = 70;
        public int VoidThreshold { get; init; } = 35;
    }

    public sealed class StarGenerationConfig
    {
        public int MaxStars { get; init; } = 3000;
        public long MinDistanceBetweenStars { get; init; } = 5_000;
        public long MaxDistanceBetweenStars { get; init; } = 15_000;
        public long MinDistanceBetweenClusters { get; init; } = 30_000;
        public long MaxDistanceBetweenClusters { get; init; } = 50_000;
        public int AttemptsPerCandidate { get; init; } = 10;
    }

    public sealed class PlanetGenerationConfig
    {
        public int MinPlanetsPerStar { get; init; } = 0;
        public int MaxPlanetsPerStar { get; init; } = 11;
        public long MinOrbitRadius { get; init; } = 1_000;
        public long MaxOrbitRadius { get; init; } = 10_000;
        public long MinDistanceBetweenPlanets { get; init; } = 500;
        /// <summary>Период оборота планеты вокруг звезды в игровых часах (1 час = 3600 с симуляции).</summary>
        public long OrbitPeriodTurnsMin { get; init; } = 720;
        public long OrbitPeriodTurnsMax { get; init; } = 2_160;
    }

    public sealed class PlayerShipConfig
    {
        public long SpawnRadius { get; init; } = 50_000;

        /// <summary>Явный lab-чертёж корабля игрока (dev-переопределение).</summary>
        public string BlueprintId { get; init; } = "";

        /// <summary>Роль чертежа для выбора корабля. Пусто — встроенный стартер.</summary>
        public string Role { get; init; } = "";

        /// <summary>Целевая масса корабля. Пусто — сумма ячеек чертежа (стартер — 5 000 000).</summary>
        public string Mass { get; init; } = "";

        /// <summary>
        /// Дополнительный свободный груз в трюме стартовых кораблей игрока и агента
        /// (LedgerId → масса). В ячейки чертежа не входит: можно тратить на постройку.
        /// </summary>
        public Dictionary<string, string> Cargo { get; init; } = new();
    }

    public sealed class SpiralGalaxyConfig
    {
        public long Radius { get; init; } = 5_000_000;
        public long CoreRadius { get; init; } = 650_000;
        public int ArmCount { get; init; } = 4;
        public double ArmTwist { get; init; } = 3.2;
        public long ArmWidthBase { get; init; } = 260_000;
        public int CoreStars { get; init; } = 3_000;
        public int ArmStars { get; init; } = 16_000;
        public int BridgeStars { get; init; } = 600;
        public int HotspotCount { get; init; } = 20;
        public long ProvinceNoiseScale { get; init; } = 450_000;
    }
}