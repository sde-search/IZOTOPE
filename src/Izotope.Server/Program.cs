using Izotope.Server.DI;
using Izotope.Server.Features.WorldOverview;

var builder = WebApplication.CreateBuilder(args);

// Авторегистрация всех ITurnPhase из сборки Server и Core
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

// Параметры вещества из конфигурации (пока захардкожены, позже — из genesis_config)
const uint substanceLedgerId = 1;
const string totalUniverseMass = "100000000000000000000000000000000";

// WorldOverview провайдер и эндпоинт
builder.Services.AddWorldOverview(pgConnectionString, tbAddress, substanceLedgerId, totalUniverseMass);

var app = builder.Build();

// Раздача статики (диагностический web-клиент)
app.UseDefaultFiles();
app.UseStaticFiles();

// API эндпоинты
app.MapWorldOverview();

app.Run();