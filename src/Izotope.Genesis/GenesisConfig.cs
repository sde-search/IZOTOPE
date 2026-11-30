using System.Text.Json;

namespace Izotope.Genesis;

/// <summary>
/// Корневая модель конфигурации генерации мира из genesis_config.json.
/// </summary>
public sealed class GenesisConfig
{
    /// <summary>Зерно детерминированной генерации.</summary>
    public int Seed { get; init; } = 42;

    /// <summary>Общий бюджет материи во Вселенной (строка для UInt128).</summary>
    public string TotalUniverseMass { get; init; } = "100000000000000000000000000000000";

    /// <summary>LedgerId базового вещества (PrimordialMatter).</summary>
    public uint SubstanceLedgerId { get; init; } = 1;

    /// <summary>Общий бюджет Протия во Вселенной (строка для UInt128).</summary>
    public string TotalProtiumMass { get; init; } = "1000000000000";

    /// <summary>Стартовый запас Протия в баке корабля (строка для UInt128).</summary>
    public string StarterShipProtium { get; init; } = "10000";

    /// <summary>Параметры мира (границы карты).</summary>
    public WorldConfig World { get; init; } = new();

    /// <summary>Параметры шума Перлина.</summary>
    public PerlinNoiseConfig PerlinNoise { get; init; } = new();

    /// <summary>Параметры генерации звёзд.</summary>
    public StarGenerationConfig StarGeneration { get; init; } = new();

    /// <summary>Параметры генерации планет.</summary>
    public PlanetGenerationConfig PlanetGeneration { get; init; } = new();

    /// <summary>Параметры стартового корабля.</summary>
    public PlayerShipConfig PlayerShip { get; init; } = new();

    /// <summary>Шаблоны сущностей со слотами.</summary>
    public IReadOnlyList<EntityTemplateDefinition> Templates { get; init; } = Array.Empty<EntityTemplateDefinition>();

    /// <summary>
    /// Загружает конфигурацию из JSON-файла.
    /// </summary>
    public static GenesisConfig Load(string path)
    {
        var json = File.ReadAllText(path);

        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
        };

        return JsonSerializer.Deserialize<GenesisConfig>(json, options) ??
               throw new InvalidOperationException("Failed to parse genesis config");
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
        /// <summary>Масштаб шума (чем больше, тем крупнее структуры).</summary>
        public long Scale { get; init; } = 120_000;

        /// <summary>Количество октав.</summary>
        public int Octaves { get; init; } = 3;

        /// <summary>Персистентность (0..100).</summary>
        public int Persistence { get; init; } = 50;

        /// <summary>Порог для кластера (0..100).</summary>
        public int ClusterThreshold { get; init; } = 70;

        /// <summary>Порог для войда (0..100).</summary>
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
    }

    public sealed class PlayerShipConfig
    {
        public long SpawnRadius { get; init; } = 50_000;
    }
}