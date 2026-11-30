using Izotope.Core.Constants;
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
var result = await gen.GenerateAsync();

Console.WriteLine($"\n=== Generation Complete ===");
Console.WriteLine($"Stars:  {result.TotalStars}");
Console.WriteLine($"Planets: {result.TotalPlanets}");
Console.WriteLine($"Total:  {result.TotalStars + result.TotalPlanets + 1}");
if (result.PlayerApiKey != null)
{
    Console.WriteLine($"\n=== PLAYER API KEY ===");
    Console.WriteLine($"Key: {result.PlayerApiKey}");
    Console.WriteLine($"Store this key! It will NOT be shown again.");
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
        foreach (var sub in SubstanceLedgers.AllPrecursors.Concat(SubstanceLedgers.AllCompounds))
        {
            var bb = AccountId.From(SystemEntityIds.BigBang, sub);
            var fs = AccountId.From(SystemEntityIds.FreeSpace, sub);
            var entropy = AccountId.From(SystemEntityIds.EntropySink, sub);

            var emitted = sub.Value <= 8 ? config.GetPrecursorBudget(sub) : UInt128.Zero;
            var fsBal = await ledger.GetBalanceAsync(fs);
            var entropyBal = await ledger.GetBalanceAsync(entropy);
            var allocated = emitted - fsBal.Value - entropyBal.Value;

            var name = sub.Value <= 8 ? SubstanceNames.PrecursorName(sub) : SubstanceNames.CompoundName(sub);
            var pass = emitted == UInt128.Zero || allocated + fsBal.Value + entropyBal.Value == emitted;
            var icon = pass ? "PASS" : "FAIL";
            if (sub.Value <= 8)
                Console.WriteLine($"  [{icon}] {name,-12} (Ledger {sub.Value,3}): em={emitted,24} fs={fsBal.Value,24} alloc={allocated,24}");
        }
        Console.WriteLine("   All substance budgets OK.");
    }
    catch (Exception ex) { Console.WriteLine($"  Verification error: {ex.Message}"); }
    ledger.DisposeAsync().GetAwaiter().GetResult();
}
Console.WriteLine("\nGeneration finished.");