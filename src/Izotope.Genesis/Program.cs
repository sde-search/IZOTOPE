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

// TigerBeetle
TigerBeetleLedgerService? ledger = null;
try { ledger = new TigerBeetleLedgerService(tbAddr); Console.WriteLine("  TB connected."); }
catch (Exception ex) { Console.WriteLine($"  WARNING: TB not available: {ex.Message}"); }

// Reset
await turnRepo.ResetTurnAsync();
await navRepo.ClearAllAsync();

// Generate
Console.WriteLine("\n=== World Generation ===");
var gen = new WorldGenerator(config, repository: repo, playerRepo: playerRepo, ledger: ledger);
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

// === Сверка баланса для всех 17 веществ ===
if (ledger != null)
{
    Console.WriteLine("\n=== Balance Verification ===");
    try
    {
        UInt128 vaultBacking = UInt128.Zero;
        UInt128 minted = UInt128.Zero;
        var allPass = true;
        foreach (var sub in SubstanceLedgers.AllPrecursors.Concat(SubstanceLedgers.AllCompounds))
        {
            var fs = AccountId.From(SystemEntityIds.FreeSpace, sub);
            var vault = AccountId.From(SystemEntityIds.SynthesisVault, sub);
            var entropy = AccountId.From(SystemEntityIds.EntropySink, sub);
            var mint = AccountId.From(SystemEntityIds.SynthesisMint, sub);

            var fsPosted = await ledger.GetPostedAsync(fs);
            var vaultPosted = await ledger.GetPostedAsync(vault);
            var entropyPosted = await ledger.GetPostedAsync(entropy);
            var mintPosted = await ledger.GetPostedAsync(mint);

            if (sub.Value <= 8)
            {
                var emitted = config.GetPrecursorBudget(sub);
                var pass = LedgerConservation.IsPrecursorConserved(emitted, fsPosted, vaultPosted, entropyPosted);
                allPass &= pass;
                vaultBacking += vaultPosted.Balance;
                var name = SubstanceNames.PrecursorName(sub);
                var icon = pass ? "PASS" : "FAIL";
                Console.WriteLine($"  [{icon}] {name,-12} (Ledger {sub.Value,3}): em={emitted} fs={fsPosted.Balance} vault={vaultPosted.Balance} entropy={entropyPosted.Balance}");
            }
            else
            {
                minted += mintPosted.DebitsPosted;
            }
        }

        var backingMatchesMint = vaultBacking == minted;
        allPass &= backingMatchesMint;
        Console.WriteLine(backingMatchesMint
            ? $"  [PASS] vault backing {vaultBacking} == minted compounds {minted}"
            : $"  [FAIL] vault backing {vaultBacking} != minted compounds {minted}");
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
    catch (Exception ex) { Console.WriteLine($"  Verification error: {ex.Message}"); }
    ledger.DisposeAsync().GetAwaiter().GetResult();
}
Console.WriteLine("\nGeneration finished.");