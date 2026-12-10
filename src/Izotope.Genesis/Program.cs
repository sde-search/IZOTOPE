using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Genesis;
using Izotope.Infrastructure.TigerBeetle;

var configPath = args.Length > 0 ? args[0]
    : Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Data", "genesis_config.json");
if (!File.Exists(configPath))
    configPath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "Izotope.Genesis", "Data", "genesis_config.json");
configPath = Path.GetFullPath(configPath);
Console.WriteLine($"Loading config from: {configPath}");

var config = GenesisConfig.Load(configPath);
var pgConn = Environment.GetEnvironmentVariable("IZOTOPE_CONNECTION_STRING") ?? "Host=localhost;Port=5432;Database=izotope;Username=izotope;Password=izotope_dev";
var tbAddr = Environment.GetEnvironmentVariable("IZOTOPE_TB_ADDRESS") ?? "3000";

Console.WriteLine($"PostgreSQL:  {pgConn}");
Console.WriteLine($"TigerBeetle: {tbAddr}");
Console.WriteLine($"Seed:        {config.Seed}");

// PostgreSQL init
var initializer = new Izotope.Infrastructure.Postgres.SchemaInitializer(pgConn);
await initializer.InitializeAsync();
var repo = new Izotope.Infrastructure.Postgres.WorldRepository(pgConn);
var playerRepo = new Izotope.Infrastructure.Postgres.PlayerRepository(pgConn);
var turnRepo = new Izotope.Infrastructure.Postgres.TurnStateRepository(pgConn);
var navRepo = new Izotope.Infrastructure.Postgres.NavigationRepository(pgConn);
var metaRepo = new Izotope.Infrastructure.Postgres.WorldMetadataRepository(pgConn);
await metaRepo.SetAsync("genesis_config", File.ReadAllText(configPath));

// TigerBeetle
TigerBeetleLedgerService? ledger = null;
try { ledger = new TigerBeetleLedgerService(tbAddr); Console.WriteLine("  TB connected."); }
catch (Exception ex) { Console.WriteLine($"  WARNING: TB not available: {ex.Message}"); }

// Reset
await turnRepo.ResetTurnAsync();
await navRepo.ClearAllAsync();

// Постоянный ключ для AI-агента (переживает перегенерацию мира; не коммитится в git)
var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
var agentKeyPath = Path.Combine(repoRoot, ".agent_api_key");
string? agentApiKey = null;
if (File.Exists(agentKeyPath))
{
    agentApiKey = File.ReadAllText(agentKeyPath).Trim();
}
else
{
    var (rawAgent, _, _) = Izotope.Infrastructure.Postgres.ApiKeyHasher.Generate();
    agentApiKey = "izo_agent_" + rawAgent["izo_".Length..];
    try { File.WriteAllText(agentKeyPath, agentApiKey + "\n"); } catch { }
}

// Generate (таблица player_events НЕ очищается при перегенерации)
Console.WriteLine("\n=== World Generation ===");
var gen = new WorldGenerator(config, repository: repo, playerRepo: playerRepo, ledger: ledger, agentApiKey: agentApiKey);
WorldGenerationResult result;
try
{
    result = await gen.GenerateAsync();
}
catch (InvalidOperationException ex)
{
    Console.WriteLine($"\nGenesis stopped: {ex.Message}");
    Environment.ExitCode = 1;
    return;
}

Console.WriteLine($"\n=== Generation Complete ===");
Console.WriteLine($"Stars:  {result.TotalStars}");
Console.WriteLine($"Planets: {result.TotalPlanets}");
Console.WriteLine($"Total:  {result.TotalStars + result.TotalPlanets + 1}");
if (result.PlayerApiKey != null)
{
    Console.WriteLine($"\n=== PLAYER API KEY ===");
    Console.WriteLine($"Key: {result.PlayerApiKey}");
    Console.WriteLine($"Store this key! It will NOT be shown again.");
    // Сохраняем ключ в файл для скрипта запуска (в корень репозитория)
    try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".api_key"), result.PlayerApiKey); } catch { }
}

var totalInDb = await repo.GetTotalEntityCountAsync();
Console.WriteLine($"\nTotal entities in DB: {totalInDb}");

var counts = await repo.GetEntityCountsByTemplateAsync();
Console.WriteLine("Entity counts:");
foreach (var (t, c) in counts) Console.WriteLine($"  {t}: {c}");

// === Сверка баланса для всех 58 веществ (4 яруса) ===
if (ledger != null)
{
    Console.WriteLine("\n=== Balance Verification (58 substances, 4 tiers) ===");
    try
    {
        var lookupIds = new List<AccountId>(SubstanceLedgers.AllSubstances.Count * 5);
        foreach (var sub in SubstanceLedgers.AllSubstances)
        {
            if (SubstanceLedgers.GetTier(sub) == 0)
                lookupIds.Add(AccountId.From(SystemEntityIds.BigBang, sub));
            lookupIds.Add(AccountId.From(SystemEntityIds.FreeSpace, sub));
            lookupIds.Add(AccountId.From(SystemEntityIds.SynthesisVault, sub));
            lookupIds.Add(AccountId.From(SystemEntityIds.EntropySink, sub));
            lookupIds.Add(AccountId.From(SystemEntityIds.SynthesisMint, sub));
        }
        foreach (var (eid, sub, _) in result.MintToEntity)
            lookupIds.Add(AccountId.From(eid, sub));

        var posted = await ledger.GetPostedBatchAsync(lookupIds);
        PostedAmounts Get(EntityId eid, LedgerId sub) =>
            posted.GetValueOrDefault(AccountId.From(eid, sub), new PostedAmounts(UInt128.Zero, UInt128.Zero));

        var allPass = true;
        var vaultByTier = new UInt128[4];
        var mintByTier = new UInt128[4];

        foreach (var sub in SubstanceLedgers.AllSubstances)
        {
            var tier = SubstanceLedgers.GetTier(sub);
            var fsPosted = Get(SystemEntityIds.FreeSpace, sub);
            var vaultPosted = Get(SystemEntityIds.SynthesisVault, sub);
            var entropyPosted = Get(SystemEntityIds.EntropySink, sub);
            var mintPosted = Get(SystemEntityIds.SynthesisMint, sub);

            vaultByTier[tier] += vaultPosted.Balance;
            mintByTier[tier] += mintPosted.DebitsPosted;

            if (tier == 0)
            {
                var emitted = Get(SystemEntityIds.BigBang, sub).DebitsPosted;
                var direct = UInt128.Zero;
                foreach (var (eid, directSub, _) in result.MintToEntity)
                    if (directSub == sub)
                        direct += Get(eid, sub).Balance;

                var pass = emitted > UInt128.Zero
                    && fsPosted.Balance + vaultPosted.Balance + entropyPosted.Balance + direct == emitted;
                allPass &= pass;
                var name = SubstanceNames.PrecursorName(sub);
                var icon = pass ? "PASS" : "FAIL";
                Console.WriteLine($"  [{icon}] {name,-12} (Ledger {sub.Value,3}): em={emitted} fs={fsPosted.Balance} vault={vaultPosted.Balance} entropy={entropyPosted.Balance}");
            }
        }

        var t0ToT1 = vaultByTier[0] == mintByTier[1];
        var t1ToT2 = vaultByTier[1] == mintByTier[2];
        var t2ToT3 = vaultByTier[2] == mintByTier[3];
        var slagZero = Get(SystemEntityIds.SynthesisMint, SubstanceLedgers.Slag).DebitsPosted == UInt128.Zero;
        allPass &= t0ToT1 && t1ToT2 && t2ToT3 && slagZero;

        Console.WriteLine($"  [{(t0ToT1 ? "PASS" : "FAIL")}] Epoch 2 (T0->T1): vault={vaultByTier[0]} == mint={mintByTier[1]}");
        Console.WriteLine($"  [{(t1ToT2 ? "PASS" : "FAIL")}] Epoch 3 (T1->T2): vault={vaultByTier[1]} == mint={mintByTier[2]}");
        Console.WriteLine($"  [{(t2ToT3 ? "PASS" : "FAIL")}] Epoch 4 (T2->T3): vault={vaultByTier[2]} == mint={mintByTier[3]}");
        Console.WriteLine($"  [{(slagZero ? "PASS" : "FAIL")}] Slag(216) not minted in genesis");

        if (!allPass)
        {
            Console.WriteLine("   Conservation check: FAIL");
            Environment.ExitCode = 1;
        }
        else
        {
            Console.WriteLine("   Conservation check: PASS");
        }
    }
    catch (Exception ex) { Console.WriteLine($"  Verification error: {ex.Message}"); Environment.ExitCode = 1; }
    ledger.DisposeAsync().GetAwaiter().GetResult();
}
Console.WriteLine("\nGeneration finished.");