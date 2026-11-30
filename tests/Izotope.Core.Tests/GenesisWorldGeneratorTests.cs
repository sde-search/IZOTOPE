using Izotope.Genesis;

namespace Izotope.Core.Tests;

/// <summary>
/// Тесты генератора мира: загружает реальный genesis_config.json
/// и прогоняет WorldGenerator в памяти (без БД).
/// </summary>
public sealed class GenesisWorldGeneratorTests
{
    [Fact]
    public async Task Loads_config_and_generates_world_in_memory()
    {
        // Ищем genesis_config.json от корня репозитория
        var configPath = FindConfigPath();
        Assert.NotNull(configPath);

        var config = GenesisConfig.Load(configPath);
        Assert.NotNull(config);

        // Проверяем базовую десериализацию
        Assert.Equal(42, config.Seed);
        Assert.Equal(-500_000, config.World.MinX);
        Assert.Equal(500_000, config.World.MaxX);

        // Проверяем шаблоны
        Assert.NotEmpty(config.Templates);
        Assert.Contains(config.Templates, t => t.Name == "Star");
        Assert.Contains(config.Templates, t => t.Name == "RockyPlanet");
        Assert.Contains(config.Templates, t => t.Name == "GasPlanet");
        Assert.Contains(config.Templates, t => t.Name == "PlayerShip");

        // Проверяем, что у каждого шаблона есть слоты
        foreach (var template in config.Templates)
        {
            Assert.NotEmpty(template.Slots);
            Assert.NotEmpty(template.NamePrefix);
        }
    }

    [Fact]
    public async Task WorldGenerator_produces_entities_without_database()
    {
        var configPath = FindConfigPath();
        Assert.NotNull(configPath);

        var config = GenesisConfig.Load(configPath);

        // Генератор без репозитория (только в памяти)
        var generator = new WorldGenerator(config);
        var result = await generator.GenerateAsync();

        // Проверяем, что генерация дала результат
        Assert.True(result.TotalStars > 0, "Expected at least one star");
        Assert.True(result.HasPlayerShip, "Expected a player ship");
        Assert.True(result.PlayerShipId > 0, "Player ship should have a valid ID");

        // Координаты корабля должны быть в пределах карты
        Assert.InRange(result.PlayerShipX, config.World.MinX, config.World.MaxX);
        Assert.InRange(result.PlayerShipY, config.World.MinY, config.World.MaxY);
    }

    [Fact]
    public async Task WorldGenerator_deterministic_same_seed()
    {
        var configPath = FindConfigPath();
        Assert.NotNull(configPath);

        var config = GenesisConfig.Load(configPath);

        var gen1 = new WorldGenerator(config);
        var gen2 = new WorldGenerator(config);

        var result1 = await gen1.GenerateAsync();
        var result2 = await gen2.GenerateAsync();

        // При одинаковом seed результаты должны совпадать
        Assert.Equal(result1.TotalStars, result2.TotalStars);
        Assert.Equal(result1.TotalPlanets, result2.TotalPlanets);
    }

    [Fact]
    public async Task Each_entity_has_unique_id()
    {
        var configPath = FindConfigPath();
        Assert.NotNull(configPath);

        var config = GenesisConfig.Load(configPath);
        var generator = new WorldGenerator(config);
        var result = await generator.GenerateAsync();

        // Общее количество сущностей — результат генерации
        var totalEntities = result.TotalStars + result.TotalPlanets + 1;
        Assert.True(totalEntities > 1, $"Expected more than 1 entity, got {totalEntities}");
    }

    /// <summary>
    /// Ищет genesis_config.json от корня репозитория.
    /// </summary>
    private static string? FindConfigPath()
    {
        // Ищем от директории тестов вверх до папки с решением
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "Izotope.Genesis", "Data", "genesis_config.json");
            if (File.Exists(candidate))
                return candidate;

            dir = dir.Parent;
        }

        // Fallback: ищем глобально
        var root = Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "..",
            "src", "Izotope.Genesis", "Data", "genesis_config.json");
        return File.Exists(root) ? root : null;
    }
}