using Izotope.Infrastructure.Glyphs;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Mechanics;
using Izotope.Server.DI;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Tests;

public class CraftEffectsTests
{
    [Fact]
    public void Craft_escrow_is_system_entity_id_six()
    {
        Assert.Equal(new EntityId(6), SystemEntityIds.CraftEscrow);
        Assert.True(SystemEntityIds.CraftEscrow.Value < SystemEntityIds.FirstEntityId);
    }

    [Fact]
    public void Add_property_mechanics_registers_craft_effect_handlers()
    {
        var services = new ServiceCollection();
        services.AddSingleton(new GlyphCodec("test-glyph-secret"));
        services.AddPropertyMechanics();
        using var provider = services.BuildServiceProvider();

        var handlers = provider.GetServices<IEffectHandler>().ToList();
        Assert.Contains(handlers, handler => handler.EffectType == typeof(BuildEntityEffect));
        Assert.Contains(handlers, handler => handler.EffectType == typeof(TransferBatchEffect));
        Assert.Contains(handlers, handler => handler.EffectType == typeof(ConvertSubstanceEffect));
    }

    [Fact]
    public void Build_entity_effect_accepts_components_from_escrow_and_planner_works()
    {
        var effect = new BuildEntityEffect(
            new EntityId(10),
            "bp_station",
            "Станок",
            "Base",
            7,
            8,
            null,
            new Dictionary<uint, UInt128>
            {
                [109] = new UInt128(0, 10),
                [209] = new UInt128(0, 20),
            },
            ["prop_craft_t1", "prop_cargo"],
            [
                new BlueprintCellRef(1, new LedgerId(109), new UInt128(0, 10)),
                new BlueprintCellRef(2, new LedgerId(209), new UInt128(0, 20)),
            ])
        {
            ComponentsFrom = SystemEntityIds.CraftEscrow,
        };

        Assert.Equal(SystemEntityIds.CraftEscrow, effect.ComponentsFrom);

        var plan = BuildEntityPlanner.Create(effect, 77);

        Assert.Equal(77, plan.Entity.Id);
        Assert.Equal(EntityTemplates.Base, plan.Entity.TemplateName);
        Assert.Equal("bp_station", plan.Entity.BlueprintId);
        Assert.Equal(["prop_craft_t1", "prop_cargo"], plan.Entity.Properties);
        Assert.Equal(7, plan.Entity.X);
        Assert.Equal(8, plan.Entity.Y);

        var slots = BlueprintSerializer.Deserialize(plan.Entity.SlotsJson);
        Assert.NotNull(slots);
        Assert.Equal(
            new UInt128(0, 30),
            slots!.Materials.Values.Aggregate(UInt128.Zero, (sum, fill) => sum + fill.Mass));
        Assert.Equal(
            new UInt128(0, 30),
            plan.Transfers.Aggregate(UInt128.Zero, (sum, transfer) => sum + transfer.Amount));
    }

    [Fact]
    public void Build_entity_effect_without_components_from_keeps_null()
    {
        var effect = new BuildEntityEffect(
            new EntityId(10),
            "bp_station",
            "Станок",
            "Base",
            0,
            0,
            null,
            new Dictionary<uint, UInt128>(),
            [],
            []);

        Assert.Null(effect.ComponentsFrom);
    }

    [Fact]
    public void Transfer_batch_effect_is_mechanic_effect_and_preserves_transfers()
    {
        var first = new TransferEffect(
            AccountId.From(new EntityId(1001), new LedgerId(101)),
            AccountId.From(SystemEntityIds.CraftEscrow, new LedgerId(101)),
            new LedgerId(101),
            new UInt128(0, 5));
        var second = new TransferEffect(
            AccountId.From(new EntityId(1001), new LedgerId(209)),
            AccountId.From(SystemEntityIds.CraftEscrow, new LedgerId(209)),
            new LedgerId(209),
            new UInt128(0, 7));

        var effect = new TransferBatchEffect([first, second]);

        Assert.IsAssignableFrom<MechanicEffect>(effect);
        Assert.Equal(2, effect.Transfers.Count);
        Assert.Equal(first, effect.Transfers[0]);
        Assert.Equal(second, effect.Transfers[1]);
    }

    [Fact]
    public void Convert_substance_effect_is_mechanic_effect_and_preserves_fields()
    {
        var effect = new ConvertSubstanceEffect(
            new EntityId(123),
            new LedgerId(101),
            new LedgerId(216),
            new UInt128(0, 42),
            "craft:123:1");

        Assert.IsAssignableFrom<MechanicEffect>(effect);
        Assert.Equal(new EntityId(123), effect.Entity);
        Assert.Equal(new LedgerId(101), effect.From);
        Assert.Equal(new LedgerId(216), effect.To);
        Assert.Equal(new UInt128(0, 42), effect.Amount);
        Assert.Equal("craft:123:1", effect.IdempotencyKey);
        Assert.Null(new ConvertSubstanceEffect(new EntityId(1), new LedgerId(1), new LedgerId(2), UInt128.One).IdempotencyKey);
    }

    [Fact]
    public void Blueprint_info_nodes_default_empty_and_keep_random_mass()
    {
        var empty = new BlueprintInfo
        {
            Id = "bp_empty",
            Name = "Пустой",
            Category = "Base",
        };
        Assert.Empty(empty.Nodes);
        Assert.Empty(empty.Cells);
        Assert.Equal(UInt128.Zero, empty.TotalMass);

        var spec = new RandomSpec
        {
            Rule = "range",
            Min = new UInt128(0, 10),
            Max = new UInt128(0, 20),
            Step = new UInt128(0, 2),
        };
        var node = new BlueprintGraphNode
        {
            Id = 1,
            Label = "T1_Fabricator",
            LedgerId = 109,
            Mass = UInt128.Zero,
            RandomMass = spec,
        };
        var info = new BlueprintInfo
        {
            Id = "bp_station",
            Name = "Станок",
            Category = "Base",
            Nodes = [node],
        };

        var stored = Assert.Single(info.Nodes);
        Assert.Equal(1, stored.Id);
        Assert.Equal(109u, stored.LedgerId);
        Assert.Equal(UInt128.Zero, stored.Mass);
        Assert.NotNull(stored.RandomMass);
        Assert.Equal("range", stored.RandomMass!.Rule);
        Assert.Equal(new UInt128(0, 10), stored.RandomMass.Min);
        Assert.Equal(new UInt128(0, 20), stored.RandomMass.Max);
        Assert.Equal(new UInt128(0, 2), stored.RandomMass.Step);
    }
}
