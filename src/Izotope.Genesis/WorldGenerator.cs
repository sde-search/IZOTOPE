using Izotope.Core.Simulation;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Genesis;

/// <summary>
/// Генератор мира: создаёт звёзды, планеты и стартовый корабль
/// на основе целочисленного шума Перлина и конфигурации.
/// Результат опционально сохраняет в PostgreSQL через WorldRepository.
/// </summary>
public sealed class WorldGenerator
{
    private readonly GenesisConfig _config;
    private readonly WorldRepository? _repository;
    private readonly NameGenerator _nameGen;
    private readonly IntegerPerlinNoise _noise;

    private long _nextEntityId = 1;

    /// <param name="config">Конфигурация генерации.</param>
    /// <param name="repository">Репозиторий для сохранения. Может быть null (тогда генерация только в памяти).</param>
    public WorldGenerator(GenesisConfig config, WorldRepository? repository = null)
    {
        _config = config;
        _repository = repository;
        _nameGen = new NameGenerator(config.Seed);
        _noise = new IntegerPerlinNoise(config.Seed);
    }

    /// <summary>
    /// Запускает полный цикл генерации мира.
    /// </summary>
    public async Task<WorldGenerationResult> GenerateAsync()
    {
        var stars = GenerateStars();
        var planets = GeneratePlanets(stars);
        var ship = GeneratePlayerShip(stars, planets);

        var allEntities = new List<WorldEntityRecord>(stars.Count + planets.Count + 1);
        allEntities.AddRange(stars);
        allEntities.AddRange(planets);
        allEntities.Add(ship);

        if (_repository != null)
        {
            await _repository.ClearAllAsync();
            await _repository.BulkInsertAsync(allEntities);
        }

        return new WorldGenerationResult
        {
            TotalStars = stars.Count,
            TotalPlanets = planets.Count,
            HasPlayerShip = true,
            PlayerShipId = ship.Id,
            PlayerShipX = ship.X,
            PlayerShipY = ship.Y,
        };
    }

    private List<WorldEntityRecord> GenerateStars()
    {
        var starTemplate = _config.Templates.First(t => t.Name == "Star");
        var stars = new List<WorldEntityRecord>();
        var w = _config.World;
        var starCfg = _config.StarGeneration;
        var noiseCfg = _config.PerlinNoise;

        // Сетка кандидатов: проходим по карте с шагом clusterDistance
        var clusterStep = starCfg.MinDistanceBetweenClusters;
        var rng = new System.Random(_config.Seed ^ 0xABCD);

        for (long gx = w.MinX + clusterStep; gx < w.MaxX && stars.Count < starCfg.MaxStars; gx += clusterStep)
        {
            for (long gy = w.MinY + clusterStep; gy < w.MaxY && stars.Count < starCfg.MaxStars; gy += clusterStep)
            {
                // Значение шума в центре региона
                var noiseVal = _noise.GetOctaveValue(
                    gx / noiseCfg.Scale,
                    gy / noiseCfg.Scale,
                    noiseCfg.Octaves,
                    noiseCfg.Persistence);

                if (noiseVal < noiseCfg.ClusterThreshold)
                    continue;

                // Пытаемся разместить звезду в этом скоплении
                var placed = TryPlaceStarInCluster(gx, gy, stars, starTemplate, starCfg, rng);
                if (placed != null)
                    stars.Add(placed);
            }
        }

        return stars;
    }

    private WorldEntityRecord? TryPlaceStarInCluster(
        long clusterX, long clusterY,
        List<WorldEntityRecord> existingStars,
        EntityTemplateDefinition starTemplate,
        GenesisConfig.StarGenerationConfig starCfg,
        System.Random rng)
    {
        for (var attempt = 0; attempt < starCfg.AttemptsPerCandidate; attempt++)
        {
            var sx = clusterX + (long)(rng.NextDouble() * starCfg.MaxDistanceBetweenStars * 2 - starCfg.MaxDistanceBetweenStars);
            var sy = clusterY + (long)(rng.NextDouble() * starCfg.MaxDistanceBetweenStars * 2 - starCfg.MaxDistanceBetweenStars);

            if (!IsWithinBounds(sx, sy))
                continue;

            // Проверяем дистанцию до существующих звёзд
            var tooClose = false;
            foreach (var existing in existingStars)
            {
                var dx = sx - existing.X;
                var dy = sy - existing.Y;
                var distSq = dx * dx + dy * dy;
                var minDistSq = starCfg.MinDistanceBetweenStars * starCfg.MinDistanceBetweenStars;

                if (distSq < minDistSq)
                {
                    tooClose = true;
                    break;
                }
            }

            if (tooClose) continue;

            var displayName = _nameGen.Generate(starTemplate.NamePrefix, (int)_nextEntityId);
            var slotsJson = BuildSlotsJson(starTemplate);
            var record = new WorldEntityRecord
            {
                Id = _nextEntityId++,
                TemplateName = starTemplate.Name,
                DisplayName = displayName,
                X = sx,
                Y = sy,
                SlotsJson = slotsJson,
            };

            return record;
        }

        return null;
    }

    private List<WorldEntityRecord> GeneratePlanets(List<WorldEntityRecord> stars)
    {
        var rockyTemplate = _config.Templates.First(t => t.Name == "RockyPlanet");
        var gasTemplate = _config.Templates.First(t => t.Name == "GasPlanet");
        var planetCfg = _config.PlanetGeneration;
        var rng = new System.Random(_config.Seed ^ 0x5678);
        var planets = new List<WorldEntityRecord>();

        foreach (var star in stars)
        {
            var planetCount = rng.Next(planetCfg.MinPlanetsPerStar, planetCfg.MaxPlanetsPerStar + 1);

            for (var p = 0; p < planetCount; p++)
            {
                var isGas = rng.Next(2) == 0;
                var template = isGas ? gasTemplate : rockyTemplate;

                var placed = TryPlacePlanet(star, planetCfg, template, planets, rng);
                if (placed != null)
                    planets.Add(placed);
            }
        }

        return planets;
    }

    private WorldEntityRecord? TryPlacePlanet(
        WorldEntityRecord star,
        GenesisConfig.PlanetGenerationConfig planetCfg,
        EntityTemplateDefinition template,
        List<WorldEntityRecord> existingPlanets,
        System.Random rng)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var angle = rng.NextDouble() * Math.PI * 2;
            var radius = planetCfg.MinOrbitRadius +
                         (long)(rng.NextDouble() * (planetCfg.MaxOrbitRadius - planetCfg.MinOrbitRadius));

            var px = star.X + (long)(Math.Cos(angle) * radius);
            var py = star.Y + (long)(Math.Sin(angle) * radius);

            if (!IsWithinBounds(px, py))
                continue;

            var minDistSq = planetCfg.MinDistanceBetweenPlanets * planetCfg.MinDistanceBetweenPlanets;
            var tooClose = false;

            foreach (var existing in existingPlanets)
            {
                var dx = px - existing.X;
                var dy = py - existing.Y;
                if (dx * dx + dy * dy < minDistSq)
                {
                    tooClose = true;
                    break;
                }
            }

            if (tooClose) continue;

            var displayName = _nameGen.Generate(template.NamePrefix, (int)_nextEntityId);
            var slotsJson = BuildSlotsJson(template);

            return new WorldEntityRecord
            {
                Id = _nextEntityId++,
                TemplateName = template.Name,
                DisplayName = displayName,
                X = px,
                Y = py,
                SlotsJson = slotsJson,
            };
        }

        return null;
    }

    private WorldEntityRecord GeneratePlayerShip(
        List<WorldEntityRecord> stars,
        List<WorldEntityRecord> planets)
    {
        var shipTemplate = _config.Templates.First(t => t.Name == "PlayerShip");
        var shipCfg = _config.PlayerShip;
        var rng = new System.Random(_config.Seed ^ 0x9ABC);

        // Пытаемся найти точку не слишком далеко от центра и не слишком близко к звёздам
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var sx = (long)(rng.NextDouble() * shipCfg.SpawnRadius * 2 - shipCfg.SpawnRadius);
            var sy = (long)(rng.NextDouble() * shipCfg.SpawnRadius * 2 - shipCfg.SpawnRadius);

            // Не спавним прямо на звезде
            var tooClose = false;
            foreach (var star in stars)
            {
                var dx = sx - star.X;
                var dy = sy - star.Y;
                if (dx * dx + dy * dy < 5000L * 5000L)
                {
                    tooClose = true;
                    break;
                }
            }

            if (tooClose) continue;

            var slotsJson = BuildSlotsJson(shipTemplate);
            return new WorldEntityRecord
            {
                Id = _nextEntityId++,
                TemplateName = shipTemplate.Name,
                DisplayName = _nameGen.Generate(shipTemplate.NamePrefix, 0),
                X = sx,
                Y = sy,
                SlotsJson = slotsJson,
            };
        }

        // Если не нашли — спавним в (0,0)
        return new WorldEntityRecord
        {
            Id = _nextEntityId++,
            TemplateName = shipTemplate.Name,
            DisplayName = _nameGen.Generate(shipTemplate.NamePrefix, 0),
            X = 0,
            Y = 0,
            SlotsJson = BuildSlotsJson(shipTemplate),
        };
    }

    private bool IsWithinBounds(long x, long y)
    {
        return x >= _config.World.MinX && x <= _config.World.MaxX &&
               y >= _config.World.MinY && y <= _config.World.MaxY;
    }

    private static string BuildSlotsJson(EntityTemplateDefinition template)
    {
        // Для v0.1 — простой JSON с ключами-слотами
        var slots = new System.Text.StringBuilder("{");
        for (var i = 0; i < template.Slots.Count; i++)
        {
            if (i > 0) slots.Append(',');
            slots.Append($"\"{template.Slots[i].SlotName}\":{{");
            slots.Append($"\"substance\":\"{template.Slots[i].SubstanceName}\",");
            slots.Append($"\"amount\":\"{template.Slots[i].Amount}\"");
            slots.Append('}');
        }
        slots.Append('}');
        return slots.ToString();
    }
}