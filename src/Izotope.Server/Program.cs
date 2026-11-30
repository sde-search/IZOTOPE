using Izotope.Infrastructure.Postgres;
using Izotope.Server.DI;
using Izotope.Server.Features.Auth;
using Izotope.Server.Features.Navigation;
using Izotope.Server.Features.Turns;
using Izotope.Server.Features.WorldOverview;

var builder = WebApplication.CreateBuilder(args);

// Авторегистрация всех ITurnPhase
builder.Services.AddTurnPhasesFromAssemblies(
    typeof(Izotope.Core.Simulation.ITurnPhase).Assembly,
    typeof(Program).Assembly
);

// Строка подключения к PostgreSQL
var pgConnectionString = builder.Configuration.GetConnectionString("Izotope")
    ?? Environment.GetEnvironmentVariable("IZOTOPE_CONNECTION_STRING");

// Адрес TigerBeetle
var tbAddress = Environment.GetEnvironmentVariable("IZOTOPE_TB_ADDRESS")
    ?? builder.Configuration.GetValue<string>("TigerBeetle:Address");

const uint substanceLedgerId = 1;
const string totalUniverseMass = "100000000000000000000000000000000";

// WorldOverview
builder.Services.AddWorldOverview(pgConnectionString, tbAddress, substanceLedgerId, totalUniverseMass);

// Auth
if (!string.IsNullOrWhiteSpace(pgConnectionString))
{
    builder.Services.AddSingleton(new PlayerRepository(pgConnectionString));
    builder.Services.AddSingleton(new TurnStateRepository(pgConnectionString));
    builder.Services.AddSingleton(new NavigationRepository(pgConnectionString));
}
builder.Services.AddAuth();
builder.Services.AddNavigation();
builder.Services.AddTurns();

var app = builder.Build();

// Auth middleware
app.UseAuthMiddleware();

// Статика
app.UseDefaultFiles();
app.UseStaticFiles();

// API эндпоинты
app.MapWorldOverview();
app.MapAuthEndpoints();
app.MapNavigationEndpoints();
app.MapTurnEndpoints();

app.Run();