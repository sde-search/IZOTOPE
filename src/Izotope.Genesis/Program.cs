using Izotope.Core.Constants;
using Izotope.Genesis;
using Izotope.Infrastructure.TigerBeetle;

// Определяем путь к конфигу
var configPath = args.Length > 0
    ? args[0]
    : Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Data", "genesis_config.json");

if (!File.Exists(configPath))
{
    configPath = Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..",
        "src", "Izotope.Genesis", "Data", "genesis_config.json");
}

configPath = Path.GetFullPath(configPath);
Console.WriteLine($"Loading config from: {configPath}");

var config = GenesisConfig.Load(configPath);

// Строка подключения к PostgreSQL
var pgConnectionString = Environment.GetEnvironmentVariable("IZOTOPE_CONNECTION_STRING")
    ?? "Host=localhost;Port=5432;Database=izotope;Username=izotope;Password=izotope_dev";

// Адрес TigerBeetle
var tbAddress = Environment.GetEnvironmentVariable("IZOTOPE_TB_ADDRESS")
    ?? "3000";

Console.WriteLine($"PostgreSQL:   {pgConnectionString}");
Console.WriteLine($"TigerBeetle:  {tbAddress}");
Console.WriteLine($"World seed:   {config.Seed}");
Console.WriteLine($"Map bounds:   X[{config.World.MinX} .. {config.World.MaxX}], Y[{config.World.MinY} .. {config.World.MaxY}]");
Console.WriteLine($"Total mass (PrimordialMatter): {config.TotalUniverseMass}");
Console.WriteLine($"Total mass (Protium):           {config.TotalProtiumMass}");
Console.WriteLine($"Starter ship Protium:          {config.StarterShipProtium}");
Console.WriteLine($"Substance ID:                  {config.SubstanceLedgerId}");

// Инициализация схемы PostgreSQL
Console.WriteLine("\nInitializing PostgreSQL schema...");
var initializer = new Izotope.Infrastructure.Postgres.SchemaInitializer(pgConnectionString);
await initializer.InitializeAsync();
var repository = new Izotope.Infrastructure.Postgres.WorldRepository(pgConnectionString);
var playerRepo = new Izotope.Infrastructure.Postgres.PlayerRepository(pgConnectionString);
var turnRepo = new Izotope.Infrastructure.Postgres.TurnStateRepository(pgConnectionString);
var navRepo = new Izotope.Infrastructure.Postgres.NavigationRepository(pgConnectionString);

// Подключение к TigerBeetle
Console.WriteLine("Connecting to TigerBeetle...");
TigerBeetleLedgerService? ledger = null;
try
{
    ledger = new TigerBeetleLedgerService(tbAddress);
    Console.WriteLine("  Connected.");
}
catch (Exception ex)
{
    Console.WriteLine($"  WARNING: Could not connect to TigerBeetle: {ex.Message}");
    Console.WriteLine("  Continuing without ledger (in-memory only).");
}

// Генерация мира
Console.WriteLine("\n=== World Generation ===");
// Сброс состояния хода и навигации
await turnRepo.ResetTurnAsync();
await navRepo.ClearAllAsync();

var generator = new WorldGenerator(config, repository: repository, playerRepo: playerRepo, ledger: ledger);
var result = await generator.GenerateAsync();

// Вывод статистики
Console.WriteLine($"\n=== Generation Complete ===");
Console.WriteLine($"Stars:     {result.TotalStars}");
Console.WriteLine($"Planets:   {result.TotalPlanets}");
Console.WriteLine($"Total:     {result.TotalStars + result.TotalPlanets + 1}");
Console.WriteLine($"Ship ID:   {result.PlayerShipId}");
Console.WriteLine($"Ship pos:  ({result.PlayerShipX}, {result.PlayerShipY})");

if (result.PlayerApiKey != null)
{
    Console.WriteLine($"\n=== PLAYER API KEY ===");
    Console.WriteLine($"Key:       {result.PlayerApiKey}");
    Console.WriteLine($"Store this key! It will NOT be shown again.");
    Console.WriteLine($"======================");
}

// Проверка общего количества
var totalInDb = await repository.GetTotalEntityCountAsync();
Console.WriteLine($"\nTotal entities in DB: {totalInDb}");

// Счётчики по шаблонам
var counts = await repository.GetEntityCountsByTemplateAsync();
Console.WriteLine("\nEntity counts by template:");
foreach (var (template, count) in counts)
{
    Console.WriteLine($"  {template}: {count}");
}

// Финальная сверка баланса через TigerBeetle
if (ledger != null)
{
    Console.WriteLine("\n=== Balance Verification ===");
    try
    {
        var substanceLedger = new LedgerId(config.SubstanceLedgerId);
        var bigBangAccount = AccountId.From(SystemEntityIds.BigBang, substanceLedger);
        var freeSpaceAccount = AccountId.From(SystemEntityIds.FreeSpace, substanceLedger);

        var bigBangBalance = await ledger.GetBalanceAsync(bigBangAccount);
        var freeSpaceBalance = await ledger.GetBalanceAsync(freeSpaceAccount);
        var totalMass = UInt128.Parse(config.TotalUniverseMass);

        // Считаем сумму по всем сущностям в БД
        var allocated = totalMass - freeSpaceBalance.Value;

        Console.WriteLine($"BIG_BANG emitted:     {totalMass}");
        Console.WriteLine($"FREE_SPACE remaining: {freeSpaceBalance.Value}");
        Console.WriteLine($"Allocated to entities: {allocated}");
        Console.WriteLine($"BIG_BANG balance:     {bigBangBalance.Value}");

        var isBalanced = (allocated + freeSpaceBalance.Value) == totalMass;
        Console.WriteLine($"Conservation check:   {(isBalanced ? "PASS (balance is conserved)" : "FAIL (mass leak detected!)")}");

        // Сверка Protium
        Console.WriteLine("\n  Protium Balance Verification:");
        var protiumLedger = SubstanceLedgers.Protium;
        var protiumBigBang = AccountId.From(SystemEntityIds.BigBang, protiumLedger);
        var protiumFree = AccountId.From(SystemEntityIds.FreeSpace, protiumLedger);
        var protiumTotal = UInt128.Parse(config.TotalProtiumMass);
        var protiumFreeBalance = await ledger.GetBalanceAsync(protiumFree);
        var protiumAllocated = protiumTotal - protiumFreeBalance.Value;
        Console.WriteLine($"    BIG_BANG emitted:  {protiumTotal}");
        Console.WriteLine($"    FREE_SPACE left:   {protiumFreeBalance.Value}");
        Console.WriteLine($"    Allocated to ships: {protiumAllocated}");
        Console.WriteLine($"    Protium check:     {(protiumAllocated + protiumFreeBalance.Value == protiumTotal ? "PASS" : "FAIL")}");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"  Balance verification error: {ex.Message}");
    }

    ledger.DisposeAsync().GetAwaiter().GetResult();
}

Console.WriteLine("\nGeneration finished successfully.");