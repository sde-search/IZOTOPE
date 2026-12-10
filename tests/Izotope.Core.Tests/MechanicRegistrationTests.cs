using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;
using Izotope.Infrastructure.Mechanics;
using Izotope.Server.DI;
using Izotope.Server.Features.Properties.Mechanics;
using Izotope.Server.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Core.Tests;

public class MechanicRegistrationTests
{
    [Fact]
    public void Add_property_mechanics_registers_speed()
    {
        var services = new ServiceCollection();
        services.AddPropertyMechanics();
        using var provider = services.BuildServiceProvider();

        var registry = provider.GetRequiredService<PropertyMechanics>();
        var mechanics = provider.GetRequiredService<MechanicRegistry>();

        Assert.NotNull(registry.Find("speed"));
        Assert.IsType<SpeedMechanic>(registry.Find("speed"));
        Assert.NotNull(mechanics.Find("speed"));
    }

    [Fact]
    public void Add_property_mechanics_registers_construction_and_build_handler()
    {
        var services = new ServiceCollection();
        services.AddPropertyMechanics();
        using var provider = services.BuildServiceProvider();

        var registry = provider.GetRequiredService<MechanicRegistry>();
        Assert.IsType<Izotope.Server.Features.Mechanics.Construction.ConstructionMechanic>(
            registry.Find("construction"));
        Assert.Contains(provider.GetServices<IEffectHandler>(),
            handler => handler.EffectType == typeof(BuildEntityEffect));
    }

    [Fact]
    public void Flag_mechanic_returns_flag_and_registry_evaluates_it()
    {
        var registry = new PropertyMechanics(new MechanicRegistry([new FlagMechanic()]));
        var context = new MechanicContext
        {
            Cells = [],
            TotalMass = UInt128.Zero,
            Properties = [],
            Traits = MaterialTraitRegistry.Default,
        };

        var result = registry.Evaluate("trade", context);

        Assert.NotNull(result);
        Assert.Equal(MechanicResultKind.Flag, result!.Value.Kind);
        Assert.Equal(1, result.Value.Value);
        Assert.Equal("", result.Value.Unit);
    }

    private sealed class FlagMechanic : IMechanic
    {
        public string Key => "trade";
        public string Title => "торговля";
        public string Description => "Разрешена ли торговля";
        public IReadOnlyList<MechanicParameter> Parameters => [];
        public MechanicResult Evaluate(MechanicContext context) => MechanicResult.Flag(true);
    }
}
