using Izotope.Server.DI;

var builder = WebApplication.CreateBuilder(args);

// Авторегистрация всех ITurnPhase из сборки Server и Core
builder.Services.AddTurnPhasesFromAssemblies(
    typeof(Izotope.Core.Simulation.ITurnPhase).Assembly,
    typeof(Program).Assembly
);

var app = builder.Build();

app.Run();