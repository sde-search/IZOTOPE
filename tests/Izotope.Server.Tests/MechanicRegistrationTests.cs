using Izotope.Infrastructure.Glyphs;
using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;
using Izotope.Infrastructure.Mechanics;
using Izotope.Server.DI;
using Izotope.Server.Features.Properties.Mechanics;
using Izotope.Server.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Tests;

public class MechanicRegistrationTests
{
    [Fact]
    public void Add_property_mechanics_with_glyph_codec_resolves_all_mechanics()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Glyphs:Secret"] = "test-secret",
            })
            .Build();
        Assert.Equal("test-secret", Izotope.Server.Services.GlyphCodecRegistration.ResolveSecret(config));

        var services = new ServiceCollection();
        services.AddGlyphCodec(config);
        services.AddPropertyMechanics();
        using var provider = services.BuildServiceProvider();

        var mechanics = provider.GetServices<IMechanic>().ToList();
        Assert.Contains(mechanics, mechanic => mechanic is Izotope.Server.Features.Mechanics.Ai.AiMechanic);
        Assert.NotNull(provider.GetRequiredService<PropertyMechanics>().Find("ai"));
        Assert.NotNull(provider.GetRequiredService<MechanicRegistry>().Find("ai"));
        Assert.NotNull(provider.GetRequiredService<GlyphCodec>());
    }

    [Fact]
    public void Add_property_mechanics_registers_speed()
    {
        var services = new ServiceCollection();
        services.AddSingleton(new GlyphCodec("test-glyph-secret"));
        services.AddPropertyMechanics();
        using var provider = services.BuildServiceProvider();

        var registry = provider.GetRequiredService<PropertyMechanics>();
        var mechanics = provider.GetRequiredService<MechanicRegistry>();

        Assert.NotNull(registry.Find("speed"));
        Assert.IsType<SpeedMechanic>(registry.Find("speed"));
        Assert.NotNull(mechanics.Find("speed"));
        Assert.NotNull(mechanics.Find("tank"));
        Assert.NotNull(mechanics.Find("fuel"));
        Assert.NotNull(mechanics.Find("fuel.economy"));
    }

    [Fact]
    public void Add_property_mechanics_registers_construction_and_build_handler()
    {
        var services = new ServiceCollection();
        services.AddSingleton(new GlyphCodec("test-glyph-secret"));
        services.AddPropertyMechanics();
        using var provider = services.BuildServiceProvider();

        var registry = provider.GetRequiredService<MechanicRegistry>();
        Assert.IsType<Izotope.Server.Features.Mechanics.Construction.ConstructionMechanic>(
            registry.Find("construction"));
        Assert.Contains(provider.GetServices<IEffectHandler>(),
            handler => handler.EffectType == typeof(BuildEntityEffect));
    }

    [Fact]
    public void Mechanic_parameters_expose_units_and_option_labels()
    {
        var speed = new SpeedMechanic();
        Assert.Equal("ед./ч", speed.Parameters.Single(p => p.Name == "base").Unit);
        Assert.Equal(["Вся масса", "Корпус", "Корпус + топливо"],
            speed.Parameters.Single(p => p.Name == "mass_mode").OptionLabels);

        var construction = new Izotope.Server.Features.Mechanics.Construction.ConstructionMechanic();
        Assert.Equal("квант/тик", construction.Parameters.Single(p => p.Name == "rate").Unit);
        Assert.Equal(["Космос", "Поверхность"],
            construction.Parameters.Single(p => p.Name == "domain").OptionLabels);

        var cargo = new Izotope.Server.Features.Mechanics.Cargo.CargoMechanic();
        Assert.Equal("квант", cargo.Parameters.Single(p => p.Name == "capacity").Unit);
        Assert.Equal(["Положить", "Взять"],
            cargo.CommandSchema.Single(f => f.Name == "action").OptionLabels);
        Assert.Equal("квант", cargo.CommandSchema.Single(f => f.Name == "amount").Unit);

        var aging = new Izotope.Server.Features.Mechanics.Aging.AgingMechanic();
        Assert.Equal("тик", aging.Parameters.Single().Unit);

        var tank = new Izotope.Server.Features.Mechanics.Tank.TankMechanic();
        Assert.Equal(["В бак", "В трюм"],
            tank.CommandSchema.Single(f => f.Name == "direction").OptionLabels);
        Assert.Equal("квант", tank.CommandSchema.Single(f => f.Name == "amount").Unit);
        Assert.Equal("квант", tank.Parameters.Single(p => p.Name == "capacity").Unit);

        var fuel = new Izotope.Server.Features.Mechanics.Fuel.FuelMechanic();
        Assert.Equal("квант/ч", fuel.Parameters.Single(p => p.Name == "burn_per_hour").Unit);
        Assert.Equal("квант", fuel.Parameters.Single(p => p.Name == "pulse_cost").Unit);
        Assert.Equal(MechanicParameterKind.Ledger,
            fuel.Parameters.Single(p => p.Name == "burn_substance").Kind);
        Assert.Equal(["Выключено", "Вся масса", "Только груз"],
            fuel.Parameters.Single(p => p.Name == "mass_mode").OptionLabels);

        var economy = new Izotope.Server.Features.Mechanics.Fuel.FuelEconomyMechanic();
        Assert.Equal("‰", economy.Parameters.Single().Unit);
        Assert.Equal("0", economy.Parameters.Single().DefaultValue);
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
