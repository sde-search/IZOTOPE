using Izotope.Infrastructure.Postgres;
using Izotope.Server.DI;
using Izotope.Server.Features.Auth;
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

// Параметры вещества из конфигурации
const uint substanceLedgerId = 1;
const string totalUniverseMass = "100000000000000000000000000000000";

// WorldOverview провайдер и эндпоинт
builder.Services.AddWorldOverview(pgConnectionString, tbAddress, substanceLedgerId, totalUniverseMass);

// Auth (если есть строка подключения, добавляем PlayerRepository)
if (!string.IsNullOrWhiteSpace(pgConnectionString))
{
    builder.Services.AddSingleton(new PlayerRepository(pgConnectionString));
}
builder.Services.AddAuth();

var app = builder.Build();

// Auth middleware (заполняет HttpContext.Items["Player"], не блокирует запросы)
app.UseAuthMiddleware();

// Раздача статики (диагностический web-клиент) — открыто
app.UseDefaultFiles();
app.UseStaticFiles();

// API эндпоинты
app.MapWorldOverview(); // открыто
app.MapAuthEndpoints(); // /api/auth/me — проверяет Items["Player"]

app.Run();