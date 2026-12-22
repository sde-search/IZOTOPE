using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.DI;
using Izotope.Server.Features.Admin;
using Izotope.Server.Features.Antenna;
using Izotope.Server.Features.Auth;
using Izotope.Server.Features.Blueprints;
using Izotope.Server.Features.Materials;
using Izotope.Server.Features.Glyphs;
using Izotope.Server.Features.Navigation;
using Izotope.Server.Features.Scan;
using Izotope.Server.Features.Turns;
using Izotope.Server.Features.WorldOverview;
using Izotope.Server.Middleware;
using Izotope.Server.Realtime;
using Izotope.Server.Services;
using Izotope.Core.Blueprints;
using Izotope.Core.Simulation;
using System.Text.Json;

// ContentRoot по умолчанию — текущий каталог (systemd задаёт WorkingDirectory релиза).
// При запуске опубликованного dll из чужого cwd без wwwroot/Data откатываемся
// на каталог сборки, а при dotnet run из корня репозитория — на src/Izotope.Server.
static bool HasServerContent(string path) =>
    Directory.Exists(Path.Combine(path, "wwwroot"))
    || Directory.Exists(Path.Combine(path, "Data"));

var contentRoot = Directory.GetCurrentDirectory();
if (!HasServerContent(contentRoot))
{
    if (HasServerContent(AppContext.BaseDirectory))
        contentRoot = AppContext.BaseDirectory;
    else
    {
        var projectRoot = Path.Combine(contentRoot, "src", "Izotope.Server");
        if (HasServerContent(projectRoot))
            contentRoot = projectRoot;
    }
}
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = contentRoot,
});

// Строка подключения к PostgreSQL
var pgConnectionString = builder.Configuration.GetConnectionString("Izotope")
    ?? Environment.GetEnvironmentVariable("IZOTOPE_CONNECTION_STRING");

const uint substanceLedgerId = 1;

if (!string.IsNullOrWhiteSpace(pgConnectionString))
{
    builder.Services.AddSingleton<ILedgerService>(new PostgresLedgerService(pgConnectionString));
}

var notificationOptions = new NotificationOptions
{
    Enabled = builder.Configuration.GetValue("Notifications:Enabled", true),
    BaseUrl = Environment.GetEnvironmentVariable("IZOTOPE_NTFY_URL")
        ?? builder.Configuration["Notifications:Url"]
        ?? "https://ntfy.sh",
    Topic = Environment.GetEnvironmentVariable("IZOTOPE_NTFY_TOPIC")
        ?? builder.Configuration["Notifications:Topic"]
        ?? "izotope",
};
var notificationSettingsStore = new NotificationSettingsStore();
builder.Services.AddSingleton(notificationSettingsStore);
builder.Services.AddSingleton<INotificationService>(new NtfyNotificationService(notificationOptions, null, notificationSettingsStore));

// WorldOverview
builder.Services.AddWorldOverview(pgConnectionString, substanceLedgerId);

var labBlueprints = new LabBlueprintFileStore(Path.Combine(builder.Environment.ContentRootPath, "Data", "lab_blueprints.json"));
builder.Services.AddSingleton(labBlueprints);
var propertyFile = Path.Combine(builder.Environment.ContentRootPath, "Data", "game_properties.json");
var propertyStore = new PropertyFileStore(propertyFile);
builder.Services.AddSingleton(propertyStore);
// Issue #114: каталог NPC-цивилизаций для лаборатории цивилизаций (Data/civilizations.json).
var civilizationsFile = Environment.GetEnvironmentVariable("IZOTOPE_CIVILIZATIONS");
if (string.IsNullOrWhiteSpace(civilizationsFile))
    civilizationsFile = Path.Combine(builder.Environment.ContentRootPath, "Data", "civilizations.json");
builder.Services.AddSingleton(new CivilizationLabFileStore(civilizationsFile));
builder.Services.AddSingleton(sp => new Izotope.Server.Services.ShipFuelProfile(
    sp.GetService<WorldRepository>(),
    propertyStore,
    sp.GetService<ILedgerService>(),
    sp.GetServices<IFuelConsumptionModifier>()));
builder.Services.AddSingleton(sp => new Izotope.Server.Services.ScannerCargoFuelService(
    sp.GetService<WorldRepository>(),
    propertyStore,
    sp.GetService<ILedgerService>(),
    sp.GetService<ShipStatsProvider>(),
    sp.GetService<Izotope.Server.Services.ShipFuelProfile>()));
builder.Services.AddSingleton(sp => new InterstellarScanService(
    sp.GetService<WorldRepository>(),
    propertyStore,
    sp.GetService<ShipStatsProvider>(),
    sp.GetService<Izotope.Server.Services.ScannerCargoFuelService>()));
builder.Services.AddScoped(sp => new ModuleMountService(
    sp.GetService<WorldRepository>(),
    sp.GetService<EntityCommandGate>(),
    sp.GetService<PlayerEventRepository>(),
    sp.GetService<IRealtimeBuffer>(),
    sp.GetService<SpatialGrid>(),
    sp.GetService<TurnStateRepository>()));
builder.Services.AddScoped(sp => new ModuleContainerService(
    sp.GetService<WorldRepository>(),
    sp.GetService<EntityCommandGate>(),
    sp.GetService<ILedgerService>(),
    sp.GetService<PropertyFileStore>(),
    sp.GetService<ShipStatsProvider>(),
    sp.GetService<PlayerDiscoveryRepository>(),
    sp.GetService<PlayerEventRepository>(),
    sp.GetService<IRealtimeBuffer>(),
    sp.GetService<SpatialGrid>(),
    sp.GetService<TurnStateRepository>(),
    sp.GetService<NavigationRepository>(),
    sp.GetService<GlyphCodec>()));
builder.Services.AddScoped(sp => new DisintegrationService(
    sp.GetService<WorldRepository>(),
    sp.GetService<EntityCommandGate>(),
    sp.GetService<ILedgerService>(),
    sp.GetService<PropertyFileStore>(),
    sp.GetService<Izotope.Core.Mechanics.IWorldView>(),
    sp.GetService<MechanicRegistry>(),
    sp.GetService<IRealtimeBuffer>(),
    sp.GetService<TurnStateRepository>(),
    sp.GetService<ActiveEntityTracker>(),
    sp.GetService<PlayerEventRepository>()));

// Auth
if (!string.IsNullOrWhiteSpace(pgConnectionString))
{
    builder.Services.AddSingleton(new PlayerRepository(pgConnectionString));
    builder.Services.AddSingleton(new TurnStateRepository(pgConnectionString));
    builder.Services.AddSingleton(new TurnPhaseLogRepository(pgConnectionString));
    builder.Services.AddSingleton(new NavigationRepository(pgConnectionString));
    builder.Services.AddSingleton(new AntennaRepository(pgConnectionString));
    builder.Services.AddSingleton(new RadarContactQuery(pgConnectionString));
    builder.Services.AddSingleton(new PlayerDiscoveryRepository(pgConnectionString));
    builder.Services.AddSingleton(new CivilizationProfileRepository(pgConnectionString));
    builder.Services.AddSingleton(new ExploredSectorRepository(pgConnectionString));
    builder.Services.AddSingleton(new PlayerEventRepository(pgConnectionString));
    builder.Services.AddSingleton(new WorldEventRepository(pgConnectionString));
    builder.Services.AddSingleton(new SignalWaveRepository(pgConnectionString));
    builder.Services.AddSingleton(new RadarEchoRepository(pgConnectionString));
    builder.Services.AddSingleton(new SimulationAccumulatorRepository(pgConnectionString));
    builder.Services.AddSingleton(new WorldMetadataRepository(pgConnectionString));
    builder.Services.AddSingleton(new IdempotencyRepository(pgConnectionString));
    builder.Services.AddSingleton(new WorldRepository(pgConnectionString));
    builder.Services.AddSingleton<Izotope.Core.Storage.IMechanicEntityStore>(
        sp => sp.GetRequiredService<WorldRepository>());
    builder.Services.AddSingleton<Izotope.Core.Mechanics.IWorldView>(
        sp => new Izotope.Server.Services.WorldView(
            sp.GetRequiredService<WorldRepository>(),
            sp.GetService<ILedgerService>()));
    builder.Services.AddSingleton<IShipStatsProvider>(
        sp => sp.GetRequiredService<ShipStatsProvider>());
    builder.Services.AddSingleton<Izotope.Core.Mechanics.IMechanicRecordStore>(
        new MechanicRecordRepository(pgConnectionString));
    builder.Services.AddSingleton(new CustomBlueprintRepository(pgConnectionString));
    builder.Services.AddSingleton(sp => new Izotope.Server.Services.BlueprintCatalogProvider(
        labBlueprints, sp.GetRequiredService<CustomBlueprintRepository>()));
    builder.Services.AddSingleton(sp => new ShipStatsProvider(
        sp.GetRequiredService<WorldRepository>(),
        labBlueprints,
        propertyStore,
        sp.GetService<ILedgerService>(),
        sp.GetService<MechanicRegistry>()));
    builder.Services.AddSingleton<IShipStatsProvider>(
        sp => sp.GetRequiredService<ShipStatsProvider>());
}

builder.Services.AddGlyphCodec(builder.Configuration);
builder.Services.AddSingleton(new RadarOptions
{
    PassiveRadius = builder.Configuration.GetValue("Radar:PassiveRadius", 15_000L), // legacy /api/scan
    NearPassiveRadius = builder.Configuration.GetValue("Radar:NearPassiveRadius", 300L),
    BaseRange360 = builder.Configuration.GetValue("Radar:BaseRange360", 1_000L),
    MaxBeamRange = builder.Configuration.GetValue("Radar:MaxBeamRange", 36_000L),
    MinSectorDeg = builder.Configuration.GetValue("Radar:MinSectorDeg", 10),
    ScannerPowerPercent = builder.Configuration.GetValue("Radar:ScannerPowerPercent", 100),
    MaxContacts = builder.Configuration.GetValue("Radar:MaxContacts", 24),
    CandidateCap = builder.Configuration.GetValue("Radar:CandidateCap", 2_000),
    SimulationMode = builder.Configuration.GetValue("Simulation:SimulationMode", "realtime") ?? "realtime",
    WaveRealtimeMinSpeedUnitsPerSec = builder.Configuration.GetValue("Radar:WaveRealtimeMinSpeedUnitsPerSec", 300L),
    WaveRealtimeSpeedMultiplier = builder.Configuration.GetValue("Radar:WaveRealtimeSpeedMultiplier", 8L),
});
builder.Services.AddSingleton(new RadarTimingOptions
{
    TickIntervalSeconds = builder.Configuration.GetValue("Simulation:TickIntervalSeconds", 3600),
    EchoTtlTicks = builder.Configuration.GetValue("Radar:EchoTtlTicks", 6),
});
builder.Services.AddSingleton(new SimulationOptions
{
    SimulationMode = builder.Configuration.GetValue("Simulation:SimulationMode", "realtime") ?? "realtime",
    AutoTickEnabled = builder.Configuration.GetValue("Simulation:AutoTickEnabled", true),
    TickIntervalSeconds = builder.Configuration.GetValue("Simulation:TickIntervalSeconds", 1),
    DtSeconds = builder.Configuration.GetValue("Simulation:DtSeconds", 1),
    FlushIntervalSeconds = builder.Configuration.GetValue("Simulation:FlushIntervalSeconds", 5),
    AgingIntervalSeconds = builder.Configuration.GetValue("Simulation:AgingIntervalSeconds", 60),
    AntennaSwitchSeconds = builder.Configuration.GetValue("Simulation:AntennaSwitchSeconds", 30),
    MaxCatchupDtSeconds = builder.Configuration.GetValue("Simulation:MaxCatchupDtSeconds", 60),
    OrbitStepSeconds = builder.Configuration.GetValue("Simulation:OrbitStepSeconds", 60),
    AllowManualTick = builder.Configuration.GetValue("Simulation:AllowManualTick", true),
});
builder.Services.AddSingleton<ActiveEntityTracker>();
builder.Services.AddSingleton<SpatialGrid>();
builder.Services.AddHostedService<SpatialGridWarmupService>();
builder.Services.AddSingleton<SimulationAccumulatorStore>(sp =>
    new SimulationAccumulatorStore(sp.GetService<SimulationAccumulatorRepository>()));
builder.Services.AddHostedService<SimulationAccumulatorFlushService>();
builder.Services.AddHostedService<SimulationWarmupService>();
builder.Services.AddSingleton<TickMetrics>();
builder.Services.AddSingleton<GlyphIdempotencyMemory>();
builder.Services.AddSingleton<NavigationIdempotencyMemory>();
builder.Services.AddSingleton<AntennaIdempotencyMemory>();
var traitFile = Path.Combine(builder.Environment.ContentRootPath, "Data", "material_traits.json");
var traitStore = new MaterialTraitFileStore(traitFile);
traitStore.LoadAndApply(Izotope.Core.Blueprints.MaterialTraitRegistry.Default);
builder.Services.AddSingleton(traitStore);
builder.Services.AddPropertyMechanics();

var nameFile = Path.Combine(builder.Environment.ContentRootPath, "Data", "substance_names.json");
var nameStore = new SubstanceNameFileStore(nameFile);
nameStore.LoadAndApply();
builder.Services.AddSingleton(nameStore);

var axisNameFile = Path.Combine(builder.Environment.ContentRootPath, "Data", "trait_axis_names.json");
var axisNameStore = new TraitAxisNameFileStore(axisNameFile);
axisNameStore.LoadAndApply();
builder.Services.AddSingleton(axisNameStore);

var recipeFile = Path.Combine(builder.Environment.ContentRootPath, "Data", "recipe_overrides.json");
var recipeStore = new RecipeFileStore(recipeFile);
recipeStore.LoadAndApply();
builder.Services.AddSingleton(recipeStore);
builder.Services.AddHostedService<Izotope.Server.Services.DataHotReloadService>();
builder.Services.AddSingleton<Izotope.Server.Services.EntityCommandGate>();
builder.Services.AddScoped(sp => new PlanetLandingService(
    sp.GetService<WorldRepository>(),
    sp.GetService<NavigationRepository>(),
    sp.GetService<EntityCommandGate>(),
    sp.GetService<PlayerEventRepository>(),
    sp.GetService<PlayerDiscoveryRepository>(),
    sp.GetService<GlyphCodec>(),
    sp.GetService<SpatialGrid>(),
    sp.GetService<TurnStateRepository>(),
    sp.GetService<IRealtimeBuffer>()));
builder.Services.AddScoped(sp => new NavigationStopService(
    sp.GetService<NavigationRepository>(),
    sp.GetService<WorldRepository>(),
    sp.GetService<ILedgerService>(),
    sp.GetService<PropertyFileStore>(),
    sp.GetService<ShipStatsProvider>(),
    sp.GetService<EntityCommandGate>(),
    sp.GetService<SimulationAccumulatorStore>(),
    sp.GetService<ActiveEntityTracker>(),
    sp.GetService<PlayerEventRepository>(),
    sp.GetService<TurnStateRepository>(),
    sp.GetService<IRealtimeBuffer>(),
    sp.GetService<Izotope.Server.Services.ShipFuelProfile>(),
    sp.GetService<AntennaRepository>(),
    sp.GetService<GlyphCodec>()));
builder.Services.AddScoped<IRealtimeBuffer, RealtimeBuffer>();
builder.Services.AddSingleton<StreamEventHistory>();
builder.Services.AddSingleton<RealtimeTicketStore>();
builder.Services.AddSingleton<IRealtimeDispatcher, SignalRRealtimeDispatcher>();
builder.Services.AddSignalR().AddJsonProtocol(options =>
{
    options.PayloadSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
});

builder.Services.AddAuth();
builder.Services.AddNavigation();
// Issue #11: ITurnPhase не регистрировать — час идёт через IServerTurnPhase + ITurnMechanic.
builder.Services.AddTurns(new TurnOptions
{
    SimulationMode = builder.Configuration.GetValue("Simulation:SimulationMode", "realtime") ?? "realtime",
    AutoTickEnabled = builder.Configuration.GetValue("Simulation:AutoTickEnabled", true),
    TickIntervalSeconds = builder.Configuration.GetValue("Simulation:TickIntervalSeconds", 1),
    DtSeconds = builder.Configuration.GetValue("Simulation:DtSeconds", 1),
    MaxCatchupDtSeconds = builder.Configuration.GetValue("Simulation:MaxCatchupDtSeconds", 60),
    AllowManualTick = builder.Configuration.GetValue("Simulation:AllowManualTick", true),
});

var app = builder.Build();

var schema = app.Services.GetService<SchemaInitializer>();
if (schema != null)
    await schema.InitializeAsync();

var savedLab = app.Services.GetService<CustomBlueprintRepository>();
if (savedLab != null)
    labBlueprints.ImportMissing(await savedLab.ListAsync());

// Запись в Data/*.json через /api/dev/* разрешена только конструктору (5180/5181),
// игровой сервер отвечает 403 до Auth/Idempotency и маппинга эндпоинтов.
app.UseWebSockets();
app.UseMiddleware<DevWriteGuard>();

// Auth + persistent Idempotency middleware
app.UseAuthMiddleware();
app.UseMiddleware<IdempotencyMiddleware>();
app.UseMiddleware<RealtimeFlushMiddleware>();

// Единая админка только на порту 5180, остальные порты редиректят на неё.
app.UseSingleAdminPage();

// Статика
app.UseDefaultFiles();
app.UseStaticFiles(StaticFileCachePolicy.Options);

// API: Map* сканируются; админка с allowAutoKey остаётся явной.
app.MapDiscoveredEndpoints(EndpointHost.Game);
app.MapAdminEndpoints(allowAutoKey: false);
app.MapHub<GameHub>("/hubs/game");

// SPA fallback нового Real-Time клиента (/app/): статика отдаётся UseStaticFiles,
// fallback только для путей без расширения (assets/*.js никогда не подменяются HTML).
app.MapWebClientSpa();

app.Run();