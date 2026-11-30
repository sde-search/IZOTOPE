using Izotope.Server.DI;
using Izotope.Server.Features.WorldOverview;

var builder = WebApplication.CreateBuilder(args);

// Авторегистрация всех ITurnPhase из сборки Server и Core
builder.Services.AddTurnPhasesFromAssemblies(
    typeof(Izotope.Core.Simulation.ITurnPhase).Assembly,
    typeof(Program).Assembly
);

// WorldOverview провайдер и эндпоинт
builder.Services.AddWorldOverview();

var app = builder.Build();

// Раздача статики (диагностический web-клиент)
app.UseDefaultFiles();
app.UseStaticFiles();

// API эндпоинты
app.MapWorldOverview();

app.Run();