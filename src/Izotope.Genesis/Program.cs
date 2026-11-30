using Izotope.Genesis;

// Определяем путь к конфигу (по умолчанию рядом с сборкой)
var configPath = args.Length > 0
    ? args[0]
    : Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Data", "genesis_config.json");

if (!File.Exists(configPath))
{
    // Fallback: ищем от корня репозитория (из src/Izotope.Genesis)
    configPath = Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..",
        "src", "Izotope.Genesis", "Data", "genesis_config.json");
}

configPath = Path.GetFullPath(configPath);
Console.WriteLine($"Loading config from: {configPath}");

var config = GenesisConfig.Load(configPath);

// Строка подключения: из переменной окружения или значение по умолчанию
var connectionString = Environment.GetEnvironmentVariable("IZOTOPE_CONNECTION_STRING")
    ?? "Host=localhost;Port=5432;Database=izotope;Username=izotope;Password=izotope_dev";

Console.WriteLine($"Connecting to PostgreSQL: {connectionString}");
Console.WriteLine($"World seed: {config.Seed}");
Console.WriteLine($"Map bounds: X[{config.World.MinX} .. {config.World.MaxX}], Y[{config.World.MinY} .. {config.World.MaxY}]");

// Инициализация схемы
var initializer = new Izotope.Infrastructure.Postgres.SchemaInitializer(connectionString);
await initializer.InitializeAsync();

// Генерация мира
Console.WriteLine("\nGenerating world...");
var repository = new Izotope.Infrastructure.Postgres.WorldRepository(connectionString);
var generator = new WorldGenerator(config, repository: repository);
var result = await generator.GenerateAsync();

// Вывод статистики
Console.WriteLine($"\n=== World Generation Complete ===");
Console.WriteLine($"Stars:     {result.TotalStars}");
Console.WriteLine($"Planets:   {result.TotalPlanets}");
Console.WriteLine($"Total:     {result.TotalStars + result.TotalPlanets + 1}");
Console.WriteLine($"Ship ID:   {result.PlayerShipId}");
Console.WriteLine($"Ship pos:  ({result.PlayerShipX}, {result.PlayerShipY})");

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

Console.WriteLine("\nGeneration finished successfully.");