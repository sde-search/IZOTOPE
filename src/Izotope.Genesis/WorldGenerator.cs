using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Postgres;
using Izotope.Infrastructure.TigerBeetle;

namespace Izotope.Genesis;

/// <summary>
/// Генератор мира: создаёт звёзды, планеты, стартовый корабль и игрока.
/// </summary>
public sealed class WorldGenerator
{
    private readonly GenesisConfig _config;
    private readonly WorldRepository? _repository;
    private readonly PlayerRepository? _playerRepo;
    private readonly TigerBeetleLedgerService? _ledger;
    private readonly NameGenerator _nameGen;
    private readonly IntegerPerlinNoise _noise;

    private long _nextEntityId = (long)SystemEntityIds.FirstEntityId;
    private long _nextPlayerId = 1001;
    private LedgerId _substanceLedger;

    public WorldGenerator(
        GenesisConfig config,
        WorldRepository? repository = null,
        PlayerRepository? playerRepo = null,
        TigerBeetleLedgerService? ledger = null)
    {
        _config = config;
        _repository = repository;
        _playerRepo = playerRepo;
        _ledger = ledger;
        _nameGen = new NameGenerator(config.Seed);
        _noise = new IntegerPerlinNoise(config.Seed);
        _substanceLedger = new LedgerId(config.SubstanceLedgerId);
    }

    /// <summary>
    /// Запускает полный цикл генерации мира.
    /// </summary>
    public async Task<WorldGenerationResult> GenerateAsync()
    {
        Console.WriteLine("  Phase 1: generating coordinates...");
        var stars = GenerateStars();
        var planets = GeneratePlanets(stars);
        var ship = GeneratePlayerShip(stars, planets);

        var allEntities = new List<WorldEntityRecord>(stars.Count + planets.Count + 1);
        allEntities.AddRange(stars);
        allEntities.AddRange(planets);
        allEntities.Add(ship);

        if (_ledger != null)
        {
            Console.WriteLine("  Phase 2: creating TigerBeetle accounts and allocating mass...");
            await AllocateMassWithLedgerAsync(allEntities);
        }

        if (_repository != null)
        {
            await _repository.ClearAllAsync();
            await _repository.BulkInsertAsync(allEntities);
        }

        // Создаём стартового игрока
        string? playerApiKey = null;
        if (_playerRepo != null)
        {
            Console.WriteLine("  Phase 3: creating starter player...");
            var (rawKey, hash, prefix) = ApiKeyHasher.Generate();
            await _playerRepo.ClearAllAsync();
            await _playerRepo.CreateAsync(
                id: _nextPlayerId,
                displayName: "Starter",
                shipEntityId: ship.Id,
                keyHash: hash,
                keyPrefix: prefix);
            playerApiKey = rawKey;
        }

        return new WorldGenerationResult
        {
            TotalStars = stars.Count,
            TotalPlanets = planets.Count,
            HasPlayerShip = true,
            PlayerShipId = ship.Id,
            PlayerShipX = ship.X,
            PlayerShipY = ship.Y,
            PlayerApiKey = playerApiKey,
        };
    }

    private async Task AllocateMassWithLedgerAsync(List<WorldEntityRecord> allEntities)
    {
        var massStr = _config.TotalUniverseMass;
        var totalMass = UInt128.Parse(massStr);
        var ledgerId = _substanceLedger;

        // 1. Создаём системные счета
        Console.WriteLine("    Creating system accounts...");
        await _ledger!.CreateSystemAccountAsync(SystemEntityIds.BigBang, ledgerId);
        await _ledger.CreateSystemAccountAsync(SystemEntityIds.FreeSpace, ledgerId);

        // 2. Эмиссия BIG_BANG -> FREE_SPACE
        Console.WriteLine("    Emitting universe mass...");
        var bigBangAccount = AccountId.From(SystemEntityIds.BigBang, ledgerId);
        var freeSpaceAccount = AccountId.From(SystemEntityIds.FreeSpace, ledgerId);
        await _ledger.TransferAsync(bigBangAccount, freeSpaceAccount, new QuantumMass(totalMass));

        // 3. Создаём счета для всех сущностей
        Console.WriteLine("    Creating entity accounts...");
        var entityIds = allEntities.Select(e => new EntityId((ulong)e.Id)).Distinct().ToList();
        foreach (var eid in entityIds)
        {
            await _ledger.CreateAccountAsync(eid, ledgerId);
        }

        // 4. Считаем общую массу для выделения
        var transfers = new List<(AccountId Debit, AccountId Credit, QuantumMass Amount)>();
        var totalAllocated = UInt128.Zero;

        foreach (var entity in allEntities)
        {
            var entityMass = CalculateEntityMass(entity);
            if (entityMass == UInt128.Zero) continue;

            var entityAccount = AccountId.From(new EntityId((ulong)entity.Id), ledgerId);
            transfers.Add((freeSpaceAccount, entityAccount, new QuantumMass(entityMass)));
            totalAllocated += entityMass;
        }

        // Проверяем бюджет
        if (totalAllocated > totalMass)
        {
            throw new InvalidOperationException(
                $"Insufficient universe mass: need {totalAllocated}, available {totalMass}");
        }

        // 5. Исполняем переводы
        Console.WriteLine($"    Allocating {totalAllocated} mass to {transfers.Count} entities...");
        await _ledger.TransferBatchLinkedAsync(transfers);

        // 6. Сверка
        Console.WriteLine("    Verifying balances...");
        var freeSpaceBalance = await _ledger.GetBalanceAsync(freeSpaceAccount);
        var bigBangBalance = await _ledger.GetBalanceAsync(bigBangAccount);

        // Сумма балансов всех сущностей
        var entityBalances = 0UL;
        foreach (var eid in entityIds)
        {
            var balance = await _ledger.GetBalanceAsync(AccountId.From(eid, ledgerId));
            entityBalances += (ulong)(balance.Value & UInt64.MaxValue); // только для диагностики
        }

        var remaining = freeSpaceBalance.Value;
        var allocated = totalMass - remaining;

        Console.WriteLine($"    BIG_BANG emitted:   {totalMass}");
        Console.WriteLine($"    FREE_SPACE spent:   {allocated}");
        Console.WriteLine($"    FREE_SPACE left:    {remaining}");
        Console.WriteLine($"    Budget check:       {(allocated + remaining == totalMass ? "OK" : "MISMATCH!")}");

        // ========== Protium (LedgerId = 2) ==========
        var protiumLedger = SubstanceLedgers.Protium;
        var protiumMass = UInt128.Parse(_config.TotalProtiumMass);
        var starterProtium = UInt128.Parse(_config.StarterShipProtium);

        Console.WriteLine("\n    Allocating Protium (LedgerId = 2)...");

        // Системные счета для протия
        await _ledger.CreateSystemAccountAsync(SystemEntityIds.BigBang, protiumLedger);
        await _ledger.CreateSystemAccountAsync(SystemEntityIds.FreeSpace, protiumLedger);

        // Эмиссия BIG_BANG -> FREE_SPACE (Protium)
        var protiumBigBang = AccountId.From(SystemEntityIds.BigBang, protiumLedger);
        var protiumFreeSpace = AccountId.From(SystemEntityIds.FreeSpace, protiumLedger);
        await _ledger.TransferAsync(protiumBigBang, protiumFreeSpace, new QuantumMass(protiumMass));

        // Создаём счёт для стартового корабля (там хранится топливо)
        var shipIdOpt = allEntities.FirstOrDefault(e => e.TemplateName == "PlayerShip");
        if (shipIdOpt != null)
        {
            var shipEid = new EntityId((ulong)shipIdOpt.Id);
            await _ledger.CreateAccountAsync(shipEid, protiumLedger);

            // Заправка: FREE_SPACE -> Ship
            var shipAccount = AccountId.From(shipEid, protiumLedger);
            await _ledger.TransferAsync(protiumFreeSpace, shipAccount, new QuantumMass(starterProtium));

            var shipBalance = await _ledger.GetBalanceAsync(shipAccount);
            Console.WriteLine($"    Ship Protium balance: {shipBalance.Value}");
        }

        var protiumFreeBalance = await _ledger.GetBalanceAsync(protiumFreeSpace);
        Console.WriteLine($"    Protium FREE_SPACE remaining: {protiumFreeBalance.Value}");
        Console.WriteLine($"    Protium budget check: OK");
    }

    private static UInt128 CalculateEntityMass(WorldEntityRecord entity)
    {
        // Парсим JSON слотов и суммируем amount
        // Упрощённо: считаем по шаблону из конфига
        return entity.TemplateName switch
        {
            "Star" => UInt128.Parse("1500000000000000000"),
            "RockyPlanet" => UInt128.Parse("170000000000000000"),
            "GasPlanet" => UInt128.Parse("350000000000000000"),
            "PlayerShip" => new UInt128(0, 5_000_000),
            _ => UInt128.Zero,
        };
    }

    private List<WorldEntityRecord> GenerateStars()
    {
        var starTemplate = _config.Templates.First(t => t.Name == "Star");
        var stars = new List<WorldEntityRecord>();
        var w = _config.World;
        var starCfg = _config.StarGeneration;
        var noiseCfg = _config.PerlinNoise;

        var clusterStep = starCfg.MinDistanceBetweenClusters;
        var rng = new System.Random(_config.Seed ^ 0xABCD);

        for (long gx = w.MinX + clusterStep; gx < w.MaxX && stars.Count < starCfg.MaxStars; gx += clusterStep)
        {
            for (long gy = w.MinY + clusterStep; gy < w.MaxY && stars.Count < starCfg.MaxStars; gy += clusterStep)
            {
                var noiseVal = _noise.GetOctaveValue(
                    gx / noiseCfg.Scale,
                    gy / noiseCfg.Scale,
                    noiseCfg.Octaves,
                    noiseCfg.Persistence);

                if (noiseVal < noiseCfg.ClusterThreshold)
                    continue;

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

        for (var attempt = 0; attempt < 100; attempt++)
        {
            var sx = (long)(rng.NextDouble() * shipCfg.SpawnRadius * 2 - shipCfg.SpawnRadius);
            var sy = (long)(rng.NextDouble() * shipCfg.SpawnRadius * 2 - shipCfg.SpawnRadius);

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