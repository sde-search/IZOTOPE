using Izotope.Server.DI;
using Izotope.Server.Features.WorldOverview;

var builder = WebApplication.CreateBuilder(args);

// Авторегистрация всех ITurnPhase из сборки Server и Core
builder.Services.AddTurnPhasesFromAssemblies(
    typeof(Izotope.Core.Simulation.ITurnPhase).Assembly,
    typeof(Program).Assembly
);

// Строка подключения к PostgreSQL (из конфигурации или переменной окружения)
var connectionString = builder.Configuration.GetConnectionString("Izotope")
    ?? Environment.GetEnvironmentVariable("IZOTOPE_CONNECTION_STRING");

// WorldOverview провайдер и эндпоинт
builder.Services.AddWorldOverview(connectionString);

var app = builder.Build();

// Раздача статики (диагностический web-клиент)
app.UseDefaultFiles();
app.UseStaticFiles();

// API эндпоинты
app.MapWorldOverview();

app.Run();