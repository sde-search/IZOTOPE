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

    private static readonly Dictionary<string, (LedgerId Compound, ulong Weight)[]> EntityComp = new()
    {
        ["Star"]        = [(SubstanceLedgers.Helios, 10)],
        ["RockyPlanet"] = [(SubstanceLedgers.Lithos, 7), (SubstanceLedgers.Aqua, 2), (SubstanceLedgers.Substrate, 1)],
        ["GasPlanet"]   = [(SubstanceLedgers.Nebulite, 6), (SubstanceLedgers.Aqua, 4)],
        ["PlayerShip"]  = [(SubstanceLedgers.Bullder, 7), (SubstanceLedgers.Circuit, 2), (SubstanceLedgers.Vita, 1)],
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

        // 4. Раскладка масс сущностей на соединения и учёт неделимых остатков деления
        var shipEid = new EntityId((ulong)all.First(e => e.TemplateName == "PlayerShip").Id);
        var (allocations, splitEntropy) = PlanEntityAllocations(all);

        // 5. Точный синтез соединений: кратная часть -> SYNTHESIS_VAULT/MINT, остаток -> ENTROPY_SINK
        foreach (var comp in SubstanceLedgers.AllCompounds)
        {
            var recipients = allocations.TryGetValue(comp, out var list)
                ? list
                : [];

            UInt128 placed = UInt128.Zero;
            foreach (var (_, amt) in recipients)
                placed += amt;

            var totalNeed = AmountToSynthesize(comp, placed);
            if (totalNeed == UInt128.Zero) continue;

            var plan = RecipeRegistry.PlanSynthesis(comp, totalNeed);

            var prep = new List<(AccountId, AccountId, QuantumMass, UInt128)>();
            foreach (var (prec, amt) in plan.PrecursorsToVault.OrderBy(p => p.Key.Value))
            {
                if (amt == UInt128.Zero) continue;
                prep.Add((AccountId.From(SystemEntityIds.FreeSpace, prec),
                    AccountId.From(SystemEntityIds.SynthesisVault, prec), new QuantumMass(amt), NextTransferId()));
            }
            foreach (var (prec, amt) in plan.PrecursorsToEntropy.OrderBy(p => p.Key.Value))
            {
                if (amt == UInt128.Zero) continue;
                prep.Add((AccountId.From(SystemEntityIds.FreeSpace, prec),
                    AccountId.From(SystemEntityIds.EntropySink, prec), new QuantumMass(amt), NextTransferId()));
            }
            if (prep.Count > 0)
                await _ledger!.TransferBatchLinkedAsync(prep, linked: false);

            var mintList = new List<(EntityId EntityId, UInt128 Amount)>(recipients);
            var extra = totalNeed - placed;
            if (extra > UInt128.Zero)
                mintList.Add((shipEid, extra));

            TrimRecipientsByRemainder(mintList, plan.RemainderAmount);

            var mint = AccountId.From(SystemEntityIds.SynthesisMint, comp);
            foreach (var (eid, amt) in mintList)
            {
                if (amt == UInt128.Zero) continue;
                var dst = AccountId.From(eid, comp);
                await _ledger!.TransferAsync(mint, dst, new QuantumMass(amt), NextTransferId());
            }
        }

        // 6. Неделимые остатки раскладки массы сущностей уходят в ENTROPY_SINK
        if (splitEntropy.Count > 0)
        {
            var entropyTransfers = new List<(AccountId, AccountId, QuantumMass, UInt128)>();
            foreach (var (prec, amt) in splitEntropy.OrderBy(p => p.Key.Value))
            {
                if (amt == UInt128.Zero) continue;
                entropyTransfers.Add((AccountId.From(SystemEntityIds.FreeSpace, prec),
                    AccountId.From(SystemEntityIds.EntropySink, prec), new QuantumMass(amt), NextTransferId()));
            }
            if (entropyTransfers.Count > 0)
                await _ledger!.TransferBatchLinkedAsync(entropyTransfers, linked: false);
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

    private (Dictionary<LedgerId, List<(EntityId, UInt128)>> Allocations, Dictionary<LedgerId, UInt128> SplitEntropy)
        PlanEntityAllocations(List<WorldEntityRecord> all)
    {
        var allocations = new Dictionary<LedgerId, List<(EntityId, UInt128)>>();
        var splitEntropy = new Dictionary<LedgerId, UInt128>();

        foreach (var entity in all)
        {
            var mass = _config.GetEntityMass(entity.TemplateName);
            if (mass == UInt128.Zero) continue;
            if (!EntityComp.TryGetValue(entity.TemplateName, out var shares) || shares.Length == 0) continue;

            var eid = new EntityId((ulong)entity.Id);
            var (parts, remainder) = IntegerShareDistributor.Distribute(mass, shares);

            foreach (var (comp, amt) in parts)
            {
                if (amt == UInt128.Zero) continue;
                if (!allocations.TryGetValue(comp, out var list))
                {
                    list = [];
                    allocations[comp] = list;
                }
                list.Add((eid, amt));
            }

            if (remainder > UInt128.Zero)
            {
                var (_, perBatch) = RecipeRegistry.GetExactBatch(shares[0].Compound);
                var precShares = perBatch.OrderBy(kv => kv.Key.Value).Select(kv => (kv.Key, kv.Value)).ToList();
                var remEntropy = IntegerShareDistributor.DistributeExact(remainder, precShares);
                foreach (var (prec, qty) in remEntropy)
                    splitEntropy[prec] = splitEntropy.GetValueOrDefault(prec, UInt128.Zero) + qty;
            }
        }

        return (allocations, splitEntropy);
    }

    private static void TrimRecipientsByRemainder(List<(EntityId EntityId, UInt128 Amount)> recipients, UInt128 remainder)
    {
        var left = remainder;
        for (var i = recipients.Count - 1; i >= 0 && left > UInt128.Zero; i--)
        {
            var (eid, amt) = recipients[i];
            if (amt >= left)
            {
                recipients[i] = (eid, amt - left);
                left = UInt128.Zero;
            }
            else
            {
                recipients[i] = (eid, UInt128.Zero);
                left -= amt;
            }
        }
    }
}