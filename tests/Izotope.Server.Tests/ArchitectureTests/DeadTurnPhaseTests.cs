using System.Reflection;
using Izotope.Core.Simulation;
using Izotope.Server.DI;
using Izotope.Server.Features.Turns;

namespace Izotope.Server.Tests.ArchitectureTests;

/// <summary>
/// Пустой ITurnPhase не должен снова сесть в сборку: тик его не вызывает.
/// </summary>
public sealed class DeadTurnPhaseTests
{
    [Fact]
    public void Server_has_no_ITurnPhase_implementations()
    {
        var found = typeof(EndpointMapper).Assembly.GetTypes()
            .Where(type => type.IsClass && !type.IsAbstract && typeof(ITurnPhase).IsAssignableFrom(type))
            .Select(type => type.FullName)
            .ToList();
        Assert.Empty(found);
    }

    [Fact]
    public void TurnProcessor_runs_IServerTurnPhase_not_ITurnPhase()
    {
        var ctor = typeof(TurnProcessor).GetConstructors().Single();
        var parameters = ctor.GetParameters().Select(p => p.ParameterType).ToList();
        Assert.Contains(parameters, type => typeof(IEnumerable<IServerTurnPhase>).IsAssignableFrom(type));
        Assert.DoesNotContain(parameters, type => typeof(ITurnPhase).IsAssignableFrom(type)
            || typeof(IEnumerable<ITurnPhase>).IsAssignableFrom(type));
    }
}
