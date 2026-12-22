using Izotope.Core.Constants;
using Izotope.Infrastructure.Postgres;
using Izotope.Naming;

using Izotope.Core.Storage;

namespace Izotope.Genesis;

/// <summary>
/// Генератор мира: координаты + 4-эпохный послойный синтез 58 веществ через ILedgerService.
/// </summary>
public sealed class WorldGenerator
{
    private readonly GenesisConfig _config;
    private readonly WorldRepository? _repository;
    private readonly PlayerRepository? _playerRepo;
    private readonly ILedgerService? _ledger;
    private readonly string? _agentApiKey;
    private readonly LabBlueprintCatalog? _labCatalog;
    private readonly IReadOnlyDictionary<string, Izotope.Core.Blueprints.GameProperty>? _propertyCatalog;
    private readonly CivilizationProfileRepository? _civilizationProfileRepo;
    private readonly EntityCoordinateGenerator _coordGen;
    private readonly Action<string>? _log;
    private ulong _transferSeq = 1;

    public WorldGenerator(GenesisConfig config, WorldRepository? repository = null,
        PlayerRepository? playerRepo = null, ILedgerService? ledger = null,
        string? agentApiKey = null, LabBlueprintCatalog? labCatalog = null,
        IReadOnlyDictionary<string, Izotope.Core.Blueprints.GameProperty>? propertyCatalog = null,
        Action<string>? log = null,
        CivilizationProfileRepository? civilizationProfileRepo = null)
    {
        _config = config; _repository = repository; _playerRepo = playerRepo; _ledger = ledger;
        _agentApiKey = agentApiKey;
        _labCatalog = labCatalog;
        _propertyCatalog = propertyCatalog;
        _civilizationProfileRepo = civilizationProfileRepo;
        _coordGen = new EntityCoordinateGenerator(config);
        _log = log;
    }

    private void Log(string message) => _log?.Invoke(message);

    public async Task<WorldGenerationResult> GenerateAsync()
    {
        Log("  Phase 1: generating coordinates...");
        var labCatalog = _labCatalog ?? LabBlueprintCatalog.Load();
        List<WorldEntityRecord> stars;
        List<WorldEntityRecord> planets;
        WorldEntityRecord ship;
        Dictionary<ulong, UInt128>? targetMasses = null;
        var all = new List<WorldEntityRecord>();

        if (_config.Spawn.Count > 0)
        {
            var spawned = GenesisSpawner.Spawn(_config, labCatalog, _coordGen);
            stars = spawned.Bodies.Where(e => e.TemplateName == EntityTemplates.Star).ToList();
            planets = spawned.Bodies.Where(e => e.TemplateName == EntityTemplates.Planet).ToList();
            ship = WithController(spawned.Ship, StarterPlayerId);
            targetMasses = spawned.TargetMasses;
            all.AddRange(spawned.Bodies);
            all.Add(ship);
        }
        else
        {
            var legacy = _coordGen.Generate();
            stars = legacy.Stars;
            planets = legacy.Planets;
            ship = WithController(legacy.Ship, StarterPlayerId);
            all.AddRange(stars);
            all.AddRange(planets);
            all.Add(ship);
        }

        WorldEntityRecord? agentShip = null;
        if (!string.IsNullOrWhiteSpace(_agentApiKey) && planets.Count > 0)
        {
            agentShip = WithController(
                SpawnAgentShipOpposite(ship, planets, all.Max(entity => entity.Id) + 1),
                AgentPlayerId);
            if (targetMasses != null
                && targetMasses.TryGetValue((ulong)ship.Id, out var shipMass))
                targetMasses[(ulong)agentShip.Id] = shipMass;
            all.Add(agentShip);
        }

        var civ = GenesisCivilizations.Bind(_config, all);
        all = civ.All.ToList();

        var sg = _config.SpiralGalaxy;
        var hotspots = _coordGen.GenerateHotspots();
        var profile = new Izotope.Core.Simulation.RegionalCompositionProfile(
            _config.Seed, sg.Radius, sg.ProvinceNoiseScale, hotspots);

        var compositions = GenesisComposition.Build(
            _config, all, profile, labCatalog, targetMasses, _propertyCatalog);
        var bodies = compositions
            .Select(pair => (new EntityId(pair.Key), pair.Value))
            .ToList();
        var environments = GenesisComposition.Environments(_config);
        var budgets = SubstanceLedgers.AllPrecursors
            .Select(precursor => (Substance: precursor, Budget: _config.GetPrecursorBudget(precursor)))
            .Where(pair => pair.Budget > UInt128.Zero)
            .ToDictionary(pair => pair.Substance, pair => pair.Budget);
        var plan = GenesisSynthesisPlanner.Build(bodies, environments, budgets);

        Log($"  Phase 1.5: populating blueprints for {all.Count} entities...");
        all = GenesisSlotPopulator.Populate(
            all, plan, labCatalog, _config.GetPlayerShipCargo(), (ulong)_config.Seed);

        if (_ledger != null)
        {
            Log($"  Phase 2: layered synthesis for {all.Count} entities via ledger...");
            await AllocateAsync(plan);
        }

        if (_repository != null)
        {
            Log("  Phase 3: writing world entities to PostgreSQL...");
            await _repository.ClearAllAsync();
            await _repository.BulkInsertAsync(all);
        }

        if (_civilizationProfileRepo != null)
        {
            await _civilizationProfileRepo.ClearAllAsync();
            if (civ.Profiles.Count > 0)
                await _civilizationProfileRepo.SaveBatchAsync(civ.Profiles);
        }

        string? key = null;
        if (_playerRepo != null)
        {
            Log("  Phase 4: creating starter player (and persistent AI-Agent)...");
            var (raw, hash, prefix) = ApiKeyHasher.Generate();
            await _playerRepo.ClearAllAsync();
            await _playerRepo.CreateAsync(
                id: StarterPlayerId,
                displayName: IdNameGenerator.Generate(StarterPlayerId, NameKind.Player),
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
                    id: AgentPlayerId,
                    displayName: IdNameGenerator.Generate(AgentPlayerId, NameKind.Player),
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
            TotalCivilizations = civ.TotalCount,
            SpaceCivilizations = civ.SpaceCount,
            PlanetCivilizations = civ.PlanetCount,
            PlayerApiKey = key,
            MintToEntity = plan.MintToEntity,
            Entities = all,
            Plan = plan,
        };
    }

    private async Task AllocateAsync(GenesisSynthesisPlan plan)
    {
        if (!await GenesisLedgerReplay.NeedsAllocationAsync(plan, _ledger!, Log))
            return;

        var accounts = BuildAccountList(plan);
        Log($"    Creating {accounts.Count} ledger accounts in batches...");
        await _ledger!.CreateAccountsBatchAsync(accounts);

        // 1. BIG_BANG -> FREE_SPACE для веществ глубины 0.
        var emission = new List<(AccountId, AccountId, QuantumMass, UInt128)>();
        foreach (var (sub, amount) in plan.Emission.OrderBy(pair => pair.Key.Value))
        {
            if (amount == UInt128.Zero) continue;
            emission.Add((AccountId.From(SystemEntityIds.BigBang, sub),
                AccountId.From(SystemEntityIds.FreeSpace, sub), new QuantumMass(amount), NextTransferId()));
        }
        await _ledger.TransferBatchLinkedAsync(emission);

        // 2. Промежуточные вещества: MINT -> FREE_SPACE.
        var mintToFree = new List<(AccountId, AccountId, QuantumMass, UInt128)>();
        foreach (var (sub, amount) in plan.MintToFreeSpace.OrderBy(pair => pair.Key.Value))
        {
            if (amount == UInt128.Zero) continue;
            mintToFree.Add((AccountId.From(SystemEntityIds.SynthesisMint, sub),
                AccountId.From(SystemEntityIds.FreeSpace, sub), new QuantumMass(amount), NextTransferId()));
        }
        await _ledger.TransferBatchLinkedAsync(mintToFree);

        // 3. Входы синтеза: FREE_SPACE -> SYNTHESIS_VAULT.
        var toVault = new List<(AccountId, AccountId, QuantumMass, UInt128)>();
        foreach (var (sub, amount) in plan.ToVault.OrderBy(pair => pair.Key.Value))
        {
            if (amount == UInt128.Zero) continue;
            toVault.Add((AccountId.From(SystemEntityIds.FreeSpace, sub),
                AccountId.From(SystemEntityIds.SynthesisVault, sub), new QuantumMass(amount), NextTransferId()));
        }
        await _ledger.TransferBatchLinkedAsync(toVault);

        // 4. Итоговые массы: MINT -> тело (для глубины 0 источник — FREE_SPACE).
        var toEntity = new List<(AccountId, AccountId, QuantumMass, UInt128)>();
        foreach (var (eid, sub, amount) in plan.MintToEntity)
        {
            if (amount == UInt128.Zero) continue;
            var source = plan.Emission.ContainsKey(sub)
                ? SystemEntityIds.FreeSpace
                : SystemEntityIds.SynthesisMint;
            toEntity.Add((AccountId.From(source, sub), AccountId.From(eid, sub),
                new QuantumMass(amount), NextTransferId()));
        }
        await _ledger.TransferBatchLinkedAsync(toEntity);

        // 5. Остатки: FREE_SPACE -> ENTROPY_SINK.
        var entropy = new List<(AccountId, AccountId, QuantumMass, UInt128)>();
        foreach (var (sub, amount) in plan.Entropy.OrderBy(pair => pair.Key.Value))
        {
            if (amount == UInt128.Zero) continue;
            entropy.Add((AccountId.From(SystemEntityIds.FreeSpace, sub),
                AccountId.From(SystemEntityIds.EntropySink, sub), new QuantumMass(amount), NextTransferId()));
        }
        await _ledger.TransferBatchLinkedAsync(entropy);
    }

    private static List<(EntityId EntityId, LedgerId LedgerId, bool IsSystem)> BuildAccountList(GenesisSynthesisPlan plan)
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

        foreach (var (eid, sub, _) in plan.MintToEntity) Add(eid, sub, isSystem: false);

        return list;
    }

    /// <summary>
    /// Стабильный id перевода. Повторный Genesis с тем же миром не создаёт вторую проводку.
    /// </summary>
    private UInt128 NextTransferId() => new(0x495A4F_0001, _transferSeq++);

    /// <summary>Постоянные id игроков Genesis: стартовый игрок и постоянный AI-агент.</summary>
    private const long StarterPlayerId = 1001;
    private const long AgentPlayerId = 1002;

    private static WorldEntityRecord WithController(WorldEntityRecord record, long playerId) => new()
    {
        Id = record.Id,
        TemplateName = record.TemplateName,
        DisplayName = record.DisplayName,
        X = record.X,
        Y = record.Y,
        SlotsJson = record.SlotsJson,
        ParentEntityId = record.ParentEntityId,
        BlueprintId = record.BlueprintId,
        Properties = record.Properties,
        State = record.State,
        ControllerPlayerId = playerId,
    };

    private WorldEntityRecord SpawnAgentShipOpposite(WorldEntityRecord starterShip, List<WorldEntityRecord> planets, long entityId)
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
            Id = entityId,
            TemplateName = starterShip.TemplateName,
            DisplayName = "SHP-AI01",
            X = sx,
            Y = anchor.Y,
            SlotsJson = "{}",
            BlueprintId = starterShip.BlueprintId,
            Properties = starterShip.Properties,
            State = starterShip.State,
        };
    }
}
