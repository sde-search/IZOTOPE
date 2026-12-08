using Izotope.Core.Constants;
using Izotope.Infrastructure.Postgres;
using Izotope.Infrastructure.TigerBeetle;
using Izotope.Naming;

using Izotope.Core.Storage;

namespace Izotope.Genesis;

/// <summary>
/// Генератор мира: координаты + 4-эпохный послойный синтез 58 веществ через TigerBeetle.
/// </summary>
public sealed class WorldGenerator
{
    private readonly GenesisConfig _config;
    private readonly WorldRepository? _repository;
    private readonly PlayerRepository? _playerRepo;
    private readonly TigerBeetleLedgerService? _ledger;
    private readonly string? _agentApiKey;
    private readonly EntityCoordinateGenerator _coordGen;
    private ulong _transferSeq = 1;

    public WorldGenerator(GenesisConfig config, WorldRepository? repository = null,
        PlayerRepository? playerRepo = null, TigerBeetleLedgerService? ledger = null,
        string? agentApiKey = null)
    {
        _config = config; _repository = repository; _playerRepo = playerRepo; _ledger = ledger;
        _agentApiKey = agentApiKey;
        _coordGen = new EntityCoordinateGenerator(config);
    }

    public async Task<WorldGenerationResult> GenerateAsync()
    {
        Console.WriteLine("  Phase 1: generating coordinates...");
        var (stars, planets, ship) = _coordGen.Generate();

        var all = new List<WorldEntityRecord>(stars.Count + planets.Count + 2);
        all.AddRange(stars); all.AddRange(planets); all.Add(ship);

        WorldEntityRecord? agentShip = null;
        if (!string.IsNullOrWhiteSpace(_agentApiKey) && planets.Count > 0)
        {
            agentShip = SpawnAgentShipOpposite(ship, planets);
            all.Add(agentShip);
        }

        var sg = _config.SpiralGalaxy;
        var hotspots = _coordGen.GenerateHotspots();
        var profile = new Izotope.Core.Simulation.RegionalCompositionProfile(
            _config.Seed, sg.Radius, sg.ProvinceNoiseScale, hotspots);
        var plan = LayeredGenesisPlanner.Build(_config, all, profile);

        Console.WriteLine($"  Phase 1.5: populating blueprints for {all.Count} entities...");
        all = GenesisSlotPopulator.Populate(all, plan);

        if (_ledger != null)
        {
            Console.WriteLine($"  Phase 2: 4-epoch synthesis for {all.Count} entities via TigerBeetle...");
            await AllocateAsync(plan);
        }

        if (_repository != null)
        {
            Console.WriteLine("  Phase 3: writing world entities to PostgreSQL...");
            await _repository.ClearAllAsync();
            await _repository.BulkInsertAsync(all);
        }

        string? key = null;
        if (_playerRepo != null)
        {
            Console.WriteLine("  Phase 4: creating starter player (and persistent AI-Agent)...");
            var (raw, hash, prefix) = ApiKeyHasher.Generate();
            await _playerRepo.ClearAllAsync();
            await _playerRepo.CreateAsync(
                id: 1001,
                displayName: IdNameGenerator.Generate(1001L, NameKind.Player),
                shipEntityId: ship.Id,
                keyHash: hash,
                keyPrefix: prefix);
            key = raw;

            if (agentShip != null && !string.IsNullOrWhiteSpace(_agentApiKey))
            {
                var trimmed = _agentApiKey.Trim();
                var agentHash = ApiKeyHasher.HashSha256Hex(trimmed);
                var agentPrefix = trimmed.Length >= 14 ? trimmed[..14] : trimmed;
                await _playerRepo.CreateAsync(
                    id: 1002,
                    displayName: IdNameGenerator.Generate(1002L, NameKind.Player),
                    shipEntityId: agentShip.Id,
                    keyHash: agentHash,
                    keyPrefix: agentPrefix);
            }
        }
        return new WorldGenerationResult
        {
            TotalStars = stars.Count,
            TotalPlanets = planets.Count,
            HasPlayerShip = true,
            PlayerShipId = ship.Id,
            PlayerShipX = ship.X,
            PlayerShipY = ship.Y,
            PlayerApiKey = key,
        };
    }

    private async Task AllocateAsync(LayeredGenesisPlan plan)
    {
        if (!await GenesisLedgerReplay.NeedsAllocationAsync(plan.PrecursorEmission, _ledger!))
            return;

        // 1. Создаём системные счета для всех 58 веществ + счета получателей (только нужные)
        var accounts = BuildAccountList(plan);
        Console.WriteLine($"    Creating {accounts.Count} TigerBeetle accounts in batches...");
        await _ledger!.CreateAccountsBatchAsync(accounts);

        // 2. Эпоха 1: эмиссия 8 прекурсоров (BIG_BANG -> FREE_SPACE) + остатки в ENTROPY_SINK
        var epoch1 = new List<(AccountId, AccountId, QuantumMass, UInt128)>();
        foreach (var prec in SubstanceLedgers.AllPrecursors)
        {
            var em = plan.PrecursorEmission.GetValueOrDefault(prec, UInt128.Zero);
            if (em > UInt128.Zero)
                epoch1.Add((AccountId.From(SystemEntityIds.BigBang, prec),
                    AccountId.From(SystemEntityIds.FreeSpace, prec), new QuantumMass(em), NextTransferId()));
        }
        await _ledger.TransferBatchLinkedAsync(epoch1, linked: false);

        // 3. Эпоха 2: Ярус 0 -> Ярус 1 (101..112)
        var epoch2 = new List<(AccountId, AccountId, QuantumMass, UInt128)>();
        foreach (var prec in SubstanceLedgers.AllPrecursors)
        {
            var toVault = plan.Tier0ToVault.GetValueOrDefault(prec, UInt128.Zero);
            if (toVault > UInt128.Zero)
                epoch2.Add((AccountId.From(SystemEntityIds.FreeSpace, prec),
                    AccountId.From(SystemEntityIds.SynthesisVault, prec), new QuantumMass(toVault), NextTransferId()));

            var toEntropy = plan.PrecursorEntropy.GetValueOrDefault(prec, UInt128.Zero);
            if (toEntropy > UInt128.Zero)
                epoch2.Add((AccountId.From(SystemEntityIds.FreeSpace, prec),
                    AccountId.From(SystemEntityIds.EntropySink, prec), new QuantumMass(toEntropy), NextTransferId()));
        }
        foreach (var (c1, amt) in plan.Tier1MintToFreeSpace.OrderBy(kv => kv.Key.Value))
            epoch2.Add((AccountId.From(SystemEntityIds.SynthesisMint, c1),
                AccountId.From(SystemEntityIds.FreeSpace, c1), new QuantumMass(amt), NextTransferId()));
        foreach (var (eid, c1, amt) in plan.Tier1DirectRecipients)
            epoch2.Add((AccountId.From(SystemEntityIds.SynthesisMint, c1),
                AccountId.From(eid, c1), new QuantumMass(amt), NextTransferId()));
        await _ledger.TransferBatchLinkedAsync(epoch2, linked: false);

        // 4. Эпоха 3: Ярус 1 -> Ярус 2 (201..215, без Slag)
        var epoch3 = new List<(AccountId, AccountId, QuantumMass, UInt128)>();
        foreach (var (c1, amt) in plan.Tier1ToVault.OrderBy(kv => kv.Key.Value))
            epoch3.Add((AccountId.From(SystemEntityIds.FreeSpace, c1),
                AccountId.From(SystemEntityIds.SynthesisVault, c1), new QuantumMass(amt), NextTransferId()));
        foreach (var (c2, amt) in plan.Tier2MintToFreeSpace.OrderBy(kv => kv.Key.Value))
            epoch3.Add((AccountId.From(SystemEntityIds.SynthesisMint, c2),
                AccountId.From(SystemEntityIds.FreeSpace, c2), new QuantumMass(amt), NextTransferId()));
        foreach (var (eid, c2, amt) in plan.Tier2DirectRecipients)
            epoch3.Add((AccountId.From(SystemEntityIds.SynthesisMint, c2),
                AccountId.From(eid, c2), new QuantumMass(amt), NextTransferId()));
        await _ledger.TransferBatchLinkedAsync(epoch3, linked: false);

        // 5. Эпоха 4: Ярус 2 -> Ярус 3 (301..322) и раскладка по телам/средам
        var epoch4 = new List<(AccountId, AccountId, QuantumMass, UInt128)>(plan.Tier2ToVault.Count + plan.Tier3Recipients.Count);
        foreach (var (c2, amt) in plan.Tier2ToVault.OrderBy(kv => kv.Key.Value))
            epoch4.Add((AccountId.From(SystemEntityIds.FreeSpace, c2),
                AccountId.From(SystemEntityIds.SynthesisVault, c2), new QuantumMass(amt), NextTransferId()));
        foreach (var (eid, c3, amt) in plan.Tier3Recipients)
            epoch4.Add((AccountId.From(SystemEntityIds.SynthesisMint, c3),
                AccountId.From(eid, c3), new QuantumMass(amt), NextTransferId()));

        Console.WriteLine($"    Executing {epoch4.Count} Epoch-4 transfers in batches...");
        await _ledger.TransferBatchLinkedAsync(epoch4, linked: false);
    }

    private static List<(EntityId EntityId, LedgerId LedgerId, bool IsSystem)> BuildAccountList(LayeredGenesisPlan plan)
    {
        var seen = new HashSet<(ulong, uint)>();
        var list = new List<(EntityId, LedgerId, bool)>();

        void Add(EntityId eid, LedgerId lid, bool isSystem)
        {
            if (seen.Add((eid.Value, lid.Value)))
                list.Add((eid, lid, isSystem));
        }

        foreach (var sub in SubstanceLedgers.AllSubstances)
        {
            if (SubstanceLedgers.GetTier(sub) == 0)
                Add(SystemEntityIds.BigBang, sub, isSystem: true);
            Add(SystemEntityIds.FreeSpace, sub, isSystem: true);
            Add(SystemEntityIds.SynthesisVault, sub, isSystem: true);
            Add(SystemEntityIds.SynthesisMint, sub, isSystem: true);
            Add(SystemEntityIds.EntropySink, sub, isSystem: true);
        }

        foreach (var (eid, sub, _) in plan.Tier1DirectRecipients) Add(eid, sub, isSystem: false);
        foreach (var (eid, sub, _) in plan.Tier2DirectRecipients) Add(eid, sub, isSystem: false);
        foreach (var (eid, sub, _) in plan.Tier3Recipients) Add(eid, sub, isSystem: false);

        return list;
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

    private WorldEntityRecord SpawnAgentShipOpposite(WorldEntityRecord starterShip, List<WorldEntityRecord> planets)
    {
        var tx = -starterShip.X;
        var ty = -starterShip.Y;
        var anchor = planets[0];
        var best = UInt128.MaxValue;
        for (var i = 0; i < planets.Count; i++)
        {
            var dx = planets[i].X - tx;
            var dy = planets[i].Y - ty;
            var ax = dx < 0 ? (ulong)(-dx) : (ulong)dx;
            var ay = dy < 0 ? (ulong)(-dy) : (ulong)dy;
            var d2 = new UInt128(0, ax) * ax + new UInt128(0, ay) * ay;
            if (d2 < best) { best = d2; anchor = planets[i]; }
        }

        var sx = Math.Clamp(anchor.X - 2_000L, _config.World.MinX, _config.World.MaxX);
        return new WorldEntityRecord
        {
            Id = starterShip.Id + 1,
            TemplateName = "PlayerShip",
            DisplayName = "SHP-AI01",
            X = sx,
            Y = anchor.Y,
            SlotsJson = "{}",
        };
    }
}
