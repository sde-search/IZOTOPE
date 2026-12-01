using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Postgres;
using Izotope.Infrastructure.TigerBeetle;

namespace Izotope.Genesis;

/// <summary>
/// Генератор мира: координаты + честный синтез веществ через TigerBeetle.
/// </summary>
public sealed class WorldGenerator
{
    private readonly GenesisConfig _config;
    private readonly WorldRepository? _repository;
    private readonly PlayerRepository? _playerRepo;
    private readonly TigerBeetleLedgerService? _ledger;
    private readonly EntityCoordinateGenerator _coordGen;
    private ulong _transferSeq = 1;

    private static readonly Dictionary<string, (LedgerId Compound, double)[]> EntityComp = new()
    {
        ["Star"]       = [(SubstanceLedgers.Helios, 1.0)],
        ["RockyPlanet"] = [(SubstanceLedgers.Lithos, 0.7), (SubstanceLedgers.Aqua, 0.2), (SubstanceLedgers.Substrate, 0.1)],
        ["GasPlanet"]  = [(SubstanceLedgers.Nebulite, 0.6), (SubstanceLedgers.Aqua, 0.4)],
        ["PlayerShip"] = [(SubstanceLedgers.Bullder, 0.7), (SubstanceLedgers.Circuit, 0.2), (SubstanceLedgers.Vita, 0.1)],
    };

    public WorldGenerator(GenesisConfig config, WorldRepository? repository = null,
        PlayerRepository? playerRepo = null, TigerBeetleLedgerService? ledger = null)
    {
        _config = config; _repository = repository; _playerRepo = playerRepo; _ledger = ledger;
        _coordGen = new EntityCoordinateGenerator(config);
    }

    public async Task<WorldGenerationResult> GenerateAsync()
    {
        Console.WriteLine("  Phase 1: generating coordinates...");
        var (stars, planets, ship) = _coordGen.Generate();

        var all = new List<WorldEntityRecord>(stars.Count + planets.Count + 1);
        all.AddRange(stars); all.AddRange(planets); all.Add(ship);

        if (_ledger != null)
        {
            Console.WriteLine("  Phase 2: allocating substances via TigerBeetle...");
            await AllocateAsync(all);
        }

        if (_repository != null)
        {
            await _repository.ClearAllAsync();
            await _repository.BulkInsertAsync(all);
        }

        string? key = null;
        if (_playerRepo != null)
        {
            Console.WriteLine("  Phase 3: creating starter player...");
            var (raw, hash, prefix) = ApiKeyHasher.Generate();
            await _playerRepo.ClearAllAsync();
            await _playerRepo.CreateAsync(id: 1001, displayName: "Starter", shipEntityId: ship.Id, keyHash: hash, keyPrefix: prefix);
            key = raw;
        }
        return new WorldGenerationResult { TotalStars = stars.Count, TotalPlanets = planets.Count,
            HasPlayerShip = true, PlayerShipId = ship.Id, PlayerShipX = ship.X, PlayerShipY = ship.Y, PlayerApiKey = key };
    }

    private async Task AllocateAsync(List<WorldEntityRecord> all)
    {
        if (!await GenesisLedgerReplay.NeedsAllocationAsync(_config, _ledger!))
            return;

        // 1. Эмиссия прекурсоров
        foreach (var prec in SubstanceLedgers.AllPrecursors)
        {
            var budget = _config.GetPrecursorBudget(prec);
            if (budget == UInt128.Zero) continue;
            await _ledger!.CreateSystemAccountAsync(SystemEntityIds.BigBang, prec);
            await _ledger.CreateSystemAccountAsync(SystemEntityIds.FreeSpace, prec);
            await _ledger.TransferAsync(AccountId.From(SystemEntityIds.BigBang, prec),
                AccountId.From(SystemEntityIds.FreeSpace, prec), new QuantumMass(budget), NextTransferId());
        }

        // 2. Системные счета для всех 17 веществ
        foreach (var sub in SubstanceLedgers.AllPrecursors.Concat(SubstanceLedgers.AllCompounds))
        {
            await _ledger!.CreateSystemAccountAsync(SystemEntityIds.SynthesisVault, sub);
            await _ledger.CreateSystemAccountAsync(SystemEntityIds.SynthesisMint, sub);
            await _ledger.CreateSystemAccountAsync(SystemEntityIds.EntropySink, sub);
        }

        // 3. Создаём entity-счета
        var eids = all.Select(e => new EntityId((ulong)e.Id)).Distinct().ToList();
        foreach (var eid in eids)
            foreach (var sub in SubstanceLedgers.AllPrecursors.Concat(SubstanceLedgers.AllCompounds))
                await _ledger!.CreateAccountAsync(eid, sub);

        // 4. Синтез соединений
        var shipEid = new EntityId((ulong)all.First(e => e.TemplateName == "PlayerShip").Id);

        foreach (var comp in SubstanceLedgers.AllCompounds)
        {
            var placed = ComputeTotalNeed(all, comp);
            var totalNeed = AmountToSynthesize(comp, placed);
            if (totalNeed == UInt128.Zero) continue;

            // Синтез: списываем прекурсоры из FREE_SPACE за массу продукта.
            // Разворачиваем рецепт до прекурсоров и списываем прекурсоры напрямую.
            var precursors = RecipeRegistry.FlattenToPrecursors(comp, totalNeed);

            var prep = new List<(AccountId, AccountId, QuantumMass, UInt128)>();
            foreach (var (prec, amt) in precursors.OrderBy(p => p.Key.Value))
            {
                if (amt == UInt128.Zero) continue;
                prep.Add((AccountId.From(SystemEntityIds.FreeSpace, prec),
                    AccountId.From(SystemEntityIds.SynthesisVault, prec), new QuantumMass(amt), NextTransferId()));
            }
            // Стартовый протий уже входит в totalNeed, прекурсоры списаны выше.
            if (prep.Count > 0)
                await _ledger!.TransferBatchLinkedAsync(prep, linked: false);

            // Продукт: распределяем по сущностям
            var mint = AccountId.From(SystemEntityIds.SynthesisMint, comp);
            foreach (var entity in all)
            {
                var amt = GetEntityCompoundAmount(entity, comp);
                if (amt == UInt128.Zero) continue;
                var dst = AccountId.From(new EntityId((ulong)entity.Id), comp);
                await _ledger!.TransferAsync(mint, dst, new QuantumMass(amt), NextTransferId());
            }

            var extra = totalNeed - placed;
            if (extra > UInt128.Zero)
            {
                var dst0 = AccountId.From(shipEid, comp);
                await _ledger!.TransferAsync(mint, dst0, new QuantumMass(extra), NextTransferId());
            }
        }
    }

    /// <summary>
    /// Масса соединения, которую нужно синтезировать: то, что лежит на сущностях,
    /// плюс стартовый протий корабля (его нет в шаблоне состава).
    /// </summary>
    private UInt128 AmountToSynthesize(LedgerId comp, UInt128 placedOnEntities)
    {
        if (comp != SubstanceLedgers.Protium)
            return placedOnEntities;

        return placedOnEntities + UInt128.Parse(_config.StarterShipProtium);
    }

    /// <summary>
    /// Стабильный id перевода. Повторный Genesis с тем же миром не создаёт вторую проводку.
    /// </summary>
    private UInt128 NextTransferId() => new(0x495A4F_0001, _transferSeq++);

    private UInt128 ComputeTotalNeed(List<WorldEntityRecord> all, LedgerId comp)
    {
        UInt128 total = UInt128.Zero;
        foreach (var e in all)
            total += GetEntityCompoundAmount(e, comp);
        return total;
    }

    private UInt128 GetEntityCompoundAmount(WorldEntityRecord e, LedgerId comp)
    {
        var mass = _config.GetEntityMass(e.TemplateName);
        if (mass == UInt128.Zero) return UInt128.Zero;
        if (!EntityComp.TryGetValue(e.TemplateName, out var comps)) return UInt128.Zero;
        foreach (var (c, f) in comps)
            if (c == comp) return mass * new UInt128(0, (ulong)(f * 1000)) / new UInt128(0, 1000);
        return UInt128.Zero;
    }
}