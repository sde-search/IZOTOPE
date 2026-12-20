using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.DI;
using Izotope.Server.Features.Admin;
using Izotope.Server.Features.Antenna;
using Izotope.Server.Features.Auth;
using Izotope.Server.Features.Blueprints;
using Izotope.Server.Features.Cargo;
using Izotope.Server.Features.Events;
using Izotope.Server.Features.Fuel;
using Izotope.Server.Features.Icons;
using Izotope.Server.Features.Materials;
using Izotope.Server.Features.Properties;
using Izotope.Server.Features.Properties.Mechanics;
using Izotope.Server.Features.Mechanics;
using Izotope.Server.Features.Mechanics.Construction;
using Izotope.Server.Features.Mechanics.Ai;
using Izotope.Server.Features.Mechanics.Craft;
using Izotope.Server.Features.Mechanics.Mining;
using Izotope.Server.Features.Mechanics.Objects;
using Izotope.Server.Features.Glyphs;
using Izotope.Server.Features.Navigation;
using Izotope.Server.Features.Scan;
using Izotope.Server.Features.Turns;
using Izotope.Server.Features.WorldOverview;
using Izotope.Server.Middleware;
using Izotope.Server.Services;
using Izotope.Core.Blueprints;
using Izotope.Core.Simulation;

var builder = WebApplication.CreateBuilder(args);

// Авторегистрация всех ITurnPhase
builder.Services.AddTurnPhasesFromAssemblies(
    typeof(Izotope.Core.Simulation.ITurnPhase).Assembly,
    typeof(Program).Assembly
);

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
builder.Services.AddSingleton(sp => new Izotope.Server.Services.ShipFuelProfile(
    sp.GetService<WorldRepository>(),
    propertyStore,
    sp.GetService<ILedgerService>(),
    sp.GetServices<IFuelConsumptionModifier>()));

// Auth
if (!string.IsNullOrWhiteSpace(pgConnectionString))
{
    builder.Services.AddSingleton(new PlayerRepository(pgConnectionString));
    builder.Services.AddSingleton(new TurnStateRepository(pgConnectionString));
    builder.Services.AddSingleton(new TurnPhaseLogRepository(pgConnectionString));
    builder.Services.AddSingleton(new NavigationRepository(pgConnectionString));
    builder.Services.AddSingleton(new AntennaRepository(pgConnectionString));
    builder.Services.AddSingleton(new RadarContactQuery(pgConnectionString));
    builder.Services.AddSingleton(new ExploredSectorRepository(pgConnectionString));
    builder.Services.AddSingleton(new PlayerEventRepository(pgConnectionString));
    builder.Services.AddSingleton(new WorldEventRepository(pgConnectionString));
    builder.Services.AddSingleton(new SignalWaveRepository(pgConnectionString));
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
        sp.GetService<ILedgerService>()));
    builder.Services.AddSingleton<IShipStatsProvider>(
        sp => sp.GetRequiredService<ShipStatsProvider>());
}

var glyphSecret = builder.Configuration["Glyphs:Secret"]
    ?? Environment.GetEnvironmentVariable("IZOTOPE_GLYPH_SECRET")
    ?? "izotope-dev-glyph-secret";
builder.Services.AddSingleton(new GlyphCodec(glyphSecret));
builder.Services.AddSingleton(new RadarOptions
{
    PassiveRadius = builder.Configuration.GetValue("Radar:PassiveRadius", 15_000L), // [STUB] временная заглушка дальности
    MaxContacts = builder.Configuration.GetValue("Radar:MaxContacts", 24),
    CandidateCap = builder.Configuration.GetValue("Radar:CandidateCap", 2_000),
});
builder.Services.AddSingleton<GlyphIdempotencyMemory>();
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

builder.Services.AddAuth();
builder.Services.AddNavigation();
builder.Services.AddTurns(new TurnOptions
{
    AutoTickEnabled = builder.Configuration.GetValue("Simulation:AutoTickEnabled", true),
    TickIntervalSeconds = builder.Configuration.GetValue("Simulation:TickIntervalSeconds", 3600),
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
app.UseMiddleware<DevWriteGuard>();

// Auth + persistent Idempotency middleware
app.UseAuthMiddleware();
app.UseMiddleware<IdempotencyMiddleware>();

// Единая админка только на порту 5180, остальные порты редиректят на неё.
app.UseSingleAdminPage();

// Статика
app.UseDefaultFiles();
app.UseStaticFiles();

// API эндпоинты
app.MapWorldOverview();
app.MapSubstanceLedger();
app.MapWorldEntity();
app.MapWorldMap();
app.MapWorldMapDensity();
app.MapAuthEndpoints();
app.MapDevKey();
app.MapNavigationEndpoints();
app.MapGlyphEndpoints();
app.MapAntennaEndpoints();
app.MapScanEndpoints();
app.MapSignalEndpoints();
app.MapTurnEndpoints();
app.MapEventsEndpoints();
app.MapFuelEndpoints();
app.MapCargoEndpoints();
app.MapBlueprintEndpoints();
app.MapCustomBlueprintEndpoints();
app.MapMaterialTraitEndpoints();
app.MapMaterialNameEndpoints();
app.MapTraitAxisEndpoints();
app.MapRecipeEndpoints();
app.MapPropertyEndpoints();
app.MapMechanicEndpoints();
app.MapSpeedCalcEndpoint();
app.MapMechanicCommandEndpoints();
app.MapConstructionEndpoints();
app.MapCraftEndpoints();
app.MapMiningEndpoints();
app.MapAiEndpoints();
app.MapObjectsEndpoints();
app.MapIconsEndpoints();
app.MapVersionEndpoints();
app.MapAdminEndpoints();

app.Run();