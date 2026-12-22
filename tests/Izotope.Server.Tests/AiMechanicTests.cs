using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Mechanics.Ai;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Mechanics;
using Izotope.Server.DI;
using Izotope.Server.Features.Mechanics.Ai;
using Izotope.Server.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Core.Tests;

public class AiMechanicTests
{
    private static readonly GlyphCodec Codec = new("test-glyph-secret");

    private static string Glyph(long x, long y) => Codec.EncodeStable(x, y);

    [Fact]
    public void Ai_is_auto_registered_and_evaluate_returns_flag()
    {
        var services = new ServiceCollection();
        services.AddSingleton(Codec);
        services.AddPropertyMechanics();
        using var provider = services.BuildServiceProvider();

        var registry = provider.GetRequiredService<MechanicRegistry>();
        var mechanic = Assert.IsType<AiMechanic>(registry.Find("ai"));
        Assert.Equal("ai", mechanic.Key);
        Assert.Equal("Искусственный интеллект", mechanic.Title);
        Assert.Empty(mechanic.Parameters);
        Assert.Empty(mechanic.ValidateParameters(new Dictionary<string, string>()));

        Assert.Contains(
            provider.GetServices<IEffectHandler>(),
            handler => handler.EffectType == typeof(SetCourseEffect));

        var program = new AiProgram
        {
            Name = "Бот",
            Steps = [new AiStep { Type = "wait", Hours = 1 }],
        };
        var enabled = Context(AiStateJson.Serialize(new AiState { Program = program, Enabled = true }));
        Assert.Equal(MechanicResultKind.Flag, mechanic.Evaluate(enabled).Kind);
        Assert.Equal(1, mechanic.Evaluate(enabled).Value);

        var disabled = Context(AiStateJson.Serialize(new AiState { Program = program, Enabled = false }));
        Assert.Equal(0, mechanic.Evaluate(disabled).Value);
        Assert.Equal(0, mechanic.Evaluate(Context("{}")).Value);
    }

    [Fact]
    public async Task Fly_to_emits_course_and_state_and_guard_blocks_repeat_turn()
    {
        var world = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 0, 0));
        var targetGlyph = Glyph(100, 200);
        var program = Program(new AiStep { Type = "fly_to", Glyph = targetGlyph });
        var state = AiStateJson.Serialize(new AiState
        {
            Program = program,
            Enabled = true,
            Status = "idle",
        });
        var runtime = Runtime(state, world, turn: 1);

        var effects = await new AiMechanic(Codec).OnTickAsync(runtime);

        var course = Assert.Single(effects.OfType<SetCourseEffect>());
        Assert.Equal(new EntityId(10), course.Entity);
        Assert.Equal(100, course.TargetX);
        Assert.Equal(200, course.TargetY);
        Assert.Equal(42, course.Speed);

        var stateEffect = Assert.Single(effects.OfType<SetStateEffect>());
        Assert.Equal("ai", stateEffect.MechanicKey);
        var parsed = AiStateJson.Parse(stateEffect.Json);
        Assert.Equal("flying", parsed.Status);
        Assert.Equal($"Полёт к {targetGlyph}", parsed.Message);
        Assert.DoesNotContain("(100", parsed.Message, StringComparison.Ordinal);
        Assert.Equal(1, parsed.LastTickTurn);
        Assert.Equal(Glyph(0, 0), parsed.LastPositionGlyph);
        Assert.Equal(0, parsed.StuckTicks);

        var repeated = await new AiMechanic(Codec).OnTickAsync(Runtime(stateEffect.Json, world, turn: 1));
        Assert.Empty(repeated);
    }

    [Fact]
    public async Task Fly_to_by_object_glyph_freezes_point_and_does_not_follow_target()
    {
        var world = new FakeWorld(
            Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001),
            Entity(40, EntityTemplates.Planet, 500, 0, controller: 1001));
        var objectGlyph = Codec.EncodeEntity(40);
        var program = Program(new AiStep { Type = "fly_to", Glyph = objectGlyph });
        var state = AiStateJson.Serialize(new AiState
        {
            Program = program,
            Enabled = true,
            Status = "idle",
        });

        var effects = await new AiMechanic(Codec).OnTickAsync(Runtime(state, world, turn: 1));
        var course = Assert.Single(effects.OfType<SetCourseEffect>());
        Assert.Equal(500, course.TargetX);
        Assert.Equal(0, course.TargetY);

        var nextJson = Assert.Single(effects.OfType<SetStateEffect>()).Json;
        var next = AiStateJson.Parse(nextJson)!;
        Assert.Equal(objectGlyph, next.Program!.Steps[0].Glyph);
        Assert.Equal(Glyph(500, 0), next.Program.Steps[0].ResolvedGlyph);

        // Планета сместилась: курс следующего тика остаётся к зафиксированной точке (500, 0).
        var movedWorld = new FakeWorld(
            Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001),
            Entity(40, EntityTemplates.Planet, 700, 100, controller: 1001));
        var second = await new AiMechanic(Codec).OnTickAsync(
            Runtime(nextJson, movedWorld, turn: 2));
        var secondCourse = Assert.Single(second.OfType<SetCourseEffect>());
        Assert.Equal(500, secondCourse.TargetX);
        Assert.Equal(0, secondCourse.TargetY);
    }

    [Fact]
    public async Task Fly_to_by_hidden_object_glyph_is_blocked_without_fog_leak()
    {
        var world = new FakeWorld(
            Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001),
            Entity(41, EntityTemplates.Planet, 500, 0, controller: 1002));
        var program = Program(new AiStep { Type = "fly_to", Glyph = Codec.EncodeEntity(41) });
        var state = AiStateJson.Serialize(new AiState
        {
            Program = program,
            Enabled = true,
            Status = "idle",
        });

        var effects = await new AiMechanic(Codec).OnTickAsync(
            Runtime(state, world, turn: 1));

        Assert.Empty(effects.OfType<SetCourseEffect>());
        var parsed = AiStateJson.Parse(Assert.Single(effects.OfType<SetStateEffect>()).Json)!;
        Assert.Equal("blocked", parsed.Status);
        Assert.Contains("не открыта", parsed.Message, StringComparison.Ordinal);
        Assert.Null(parsed.Program!.Steps[0].ResolvedGlyph);
    }

    [Fact]
    public async Task Fly_to_marks_blocked_when_ship_does_not_move_for_two_ticks()
    {
        var world = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 0, 0));
        var program = Program(new AiStep { Type = "fly_to", Glyph = Glyph(100, 200) });
        var first = new AiState
        {
            Program = program,
            Enabled = true,
            Status = "flying",
            LastTickTurn = 1,
            LastPositionGlyph = Glyph(0, 0),
        };
        var second = await new AiMechanic(Codec).OnTickAsync(
            Runtime(AiStateJson.Serialize(first), world, turn: 2));

        var afterSecond = AiStateJson.Parse(Assert.Single(second.OfType<SetStateEffect>()).Json);
        Assert.Equal("flying", afterSecond.Status);
        Assert.Equal(1, afterSecond.StuckTicks);
        Assert.Single(second.OfType<SetCourseEffect>());

        var third = await new AiMechanic(Codec).OnTickAsync(
            Runtime(AiStateJson.Serialize(afterSecond), world, turn: 3));

        Assert.Empty(third.OfType<SetCourseEffect>());
        var afterThird = AiStateJson.Parse(Assert.Single(third.OfType<SetStateEffect>()).Json);
        Assert.Equal("blocked", afterThird.Status);
        Assert.Contains("Корабль не движется", afterThird.Message, StringComparison.Ordinal);
        Assert.Equal(2, afterThird.StuckTicks);
    }

    [Fact]
    public async Task Arrival_advances_to_mine_step_and_keeps_step()
    {
        var world = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 100, 200))
            .WithBalances(10, (new LedgerId(315), new UInt128(0, 10)));
        var properties = new[]
        {
            AiProperty(),
            MiningProperty(automatable: true),
            CargoProperty("100"),
        };
        var program = Program(
            new AiStep { Type = "fly_to", Glyph = Glyph(100, 200) },
            new AiStep { Type = "mine", Property = "mining.t1" });
        var state = AiStateJson.Serialize(new AiState
        {
            Program = program,
            Enabled = true,
            Status = "flying",
            LastTickTurn = 1,
            LastPositionGlyph = Glyph(0, 0),
        });
        var runtime = Runtime(
            state, world, turn: 2, properties: properties,
            cells: [new MaterialFill(new LedgerId(315), new UInt128(0, 10))]);

        var effects = await new AiMechanic(Codec).OnTickAsync(runtime);

        Assert.Empty(effects.OfType<SetCourseEffect>());
        var parsed = AiStateOf(effects);
        Assert.Equal(1, parsed.StepIndex);
        Assert.Equal("mining", parsed.Status);
        Assert.Equal("Добыча: mining.t1", parsed.Message);
        var mining = MiningStateOf(effects, "mining.t1");
        Assert.Equal(107u, mining.SelectedSubstance);
        Assert.True(mining.Enabled);
        Assert.Equal(2, parsed.LastTickTurn);
        Assert.Equal(Glyph(100, 200), parsed.LastPositionGlyph);
    }

    [Fact]
    public async Task Mine_without_automatable_property_is_blocked()
    {
        var world = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 0, 0));
        var program = Program(new AiStep { Type = "mine", Property = "mining.t1" });
        var state = AiStateJson.Serialize(new AiState
        {
            Program = program,
            Enabled = true,
        });
        var props = new[] { AiProperty(), MiningProperty(automatable: false), CargoProperty("100") };

        var effects = await new AiMechanic(Codec).OnTickAsync(Runtime(state, world, turn: 1, properties: props));

        var parsed = AiStateJson.Parse(Assert.Single(effects.OfType<SetStateEffect>()).Json);
        Assert.Equal("blocked", parsed.Status);
        Assert.Contains("Доступно для ИИ", parsed.Message, StringComparison.Ordinal);
        Assert.Equal(0, parsed.StepIndex);
    }

    [Fact]
    public async Task Mine_blocks_when_cargo_is_full()
    {
        var world = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 0, 0))
            .WithBalances(10, (new LedgerId(315), new UInt128(0, 110)));
        var properties = new[]
        {
            AiProperty(),
            MiningProperty(automatable: true),
            CargoProperty("100"),
        };
        var program = Program(new AiStep { Type = "mine", Property = "mining.t1" });
        var state = AiStateJson.Serialize(new AiState
        {
            Program = program,
            Enabled = true,
        });
        var runtime = Runtime(
            state, world, turn: 1, properties: properties,
            cells: [new MaterialFill(new LedgerId(315), new UInt128(0, 10))]);

        var effects = await new AiMechanic(Codec).OnTickAsync(runtime);

        var parsed = AiStateJson.Parse(Assert.Single(effects.OfType<SetStateEffect>()).Json);
        Assert.Equal("blocked", parsed.Status);
        Assert.Contains("Трюм заполнен", parsed.Message, StringComparison.Ordinal);
        Assert.Contains("cargo_full", parsed.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mine_without_cargo_property_is_not_blocked_by_cargo()
    {
        var world = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 0, 0));
        var properties = new[] { AiProperty(), MiningProperty(automatable: true) };
        var program = Program(new AiStep { Type = "mine", Property = "mining.t1" });
        var state = AiStateJson.Serialize(new AiState
        {
            Program = program,
            Enabled = true,
        });

        var effects = await new AiMechanic(Codec).OnTickAsync(
            Runtime(state, world, turn: 1, properties: properties));

        var parsed = AiStateOf(effects);
        Assert.Equal("mining", parsed.Status);
        Assert.Equal(107u, MiningStateOf(effects, "mining.t1").SelectedSubstance);
    }

    [Fact]
    public async Task Mine_selects_property_substance_when_channel_has_none()
    {
        var world = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 0, 0));
        var properties = new[] { AiProperty(), MiningProperty(automatable: true), CargoProperty("1000") };
        var program = Program(new AiStep { Type = "mine", Property = "mining.t1" });
        var state = AiStateJson.Serialize(new AiState { Program = program, Enabled = true });

        var effects = await new AiMechanic(Codec).OnTickAsync(Runtime(state, world, turn: 1, properties: properties));

        Assert.Equal(107u, MiningStateOf(effects, "mining.t1").SelectedSubstance);
        Assert.Equal("mining", AiStateOf(effects).Status);
    }

    [Fact]
    public async Task Wait_counts_down_and_completes_program()
    {
        var world = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 0, 0));
        var program = Program(new AiStep { Type = "wait", Hours = 2 });
        var state = AiStateJson.Serialize(new AiState
        {
            Program = program,
            Enabled = true,
        });

        var first = await new AiMechanic(Codec).OnTickAsync(Runtime(state, world, turn: 1));
        var afterFirst = AiStateJson.Parse(Assert.Single(first.OfType<SetStateEffect>()).Json);
        Assert.Equal("waiting", afterFirst.Status);
        Assert.Equal(2, afterFirst.WaitTurns);
        Assert.Equal("Ожидание: 2 ч.", afterFirst.Message);

        var second = await new AiMechanic(Codec).OnTickAsync(
            Runtime(AiStateJson.Serialize(afterFirst), world, turn: 2));
        var afterSecond = AiStateJson.Parse(Assert.Single(second.OfType<SetStateEffect>()).Json);
        Assert.Equal("waiting", afterSecond.Status);
        Assert.Equal(1, afterSecond.WaitTurns);

        var third = await new AiMechanic(Codec).OnTickAsync(
            Runtime(AiStateJson.Serialize(afterSecond), world, turn: 3));
        var afterThird = AiStateJson.Parse(Assert.Single(third.OfType<SetStateEffect>()).Json);
        Assert.Equal("completed", afterThird.Status);
        Assert.Equal("Программа завершена.", afterThird.Message);
        Assert.True(afterThird.Enabled);
        Assert.Equal(1, afterThird.StepIndex);

        Assert.Empty(await new AiMechanic(Codec).OnTickAsync(
            Runtime(AiStateJson.Serialize(afterThird), world, turn: 4)));
    }

    [Fact]
    public async Task Repeat_restarts_program_after_last_step()
    {
        var world = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 0, 0));
        var program = new AiProgram
        {
            Name = "Цикл",
            Repeat = true,
            Steps =
            [
                new AiStep { Type = "fly_to", Glyph = Glyph(0, 0) },
                new AiStep { Type = "fly_to", Glyph = Glyph(0, 0) },
            ],
        };
        var state = AiStateJson.Serialize(new AiState
        {
            Program = program,
            Enabled = true,
        });

        var effects = await new AiMechanic(Codec).OnTickAsync(Runtime(state, world, turn: 5));

        Assert.Empty(effects.OfType<SetCourseEffect>());
        var parsed = AiStateJson.Parse(Assert.Single(effects.OfType<SetStateEffect>()).Json);
        Assert.Equal("idle", parsed.Status);
        Assert.Equal(0, parsed.StepIndex);
        Assert.Equal(0, parsed.WaitTurns);
        Assert.Equal(5, parsed.LastTickTurn);
    }

    [Fact]
    public async Task Disabled_paused_and_completed_states_do_nothing()
    {
        var world = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 0, 0));
        var program = Program(new AiStep { Type = "fly_to", Glyph = Glyph(10, 10) });
        var mechanic = new AiMechanic(Codec);

        var disabled = AiStateJson.Serialize(new AiState
        {
            Program = program,
            Enabled = false,
            Status = "paused",
        });
        Assert.Empty(await mechanic.OnTickAsync(Runtime(disabled, world, turn: 1)));

        var paused = AiStateJson.Serialize(new AiState
        {
            Program = program,
            Enabled = true,
            Status = "paused",
        });
        Assert.Empty(await mechanic.OnTickAsync(Runtime(paused, world, turn: 1)));

        var completed = AiStateJson.Serialize(new AiState
        {
            Program = program,
            Enabled = true,
            Status = "completed",
        });
        Assert.Empty(await mechanic.OnTickAsync(Runtime(completed, world, turn: 1)));
    }

    [Fact]
    public async Task Fly_to_with_unreadable_glyph_is_blocked_without_course()
    {
        var world = new FakeWorld(Entity(10, EntityTemplates.PlayerShip, 0, 0));
        var program = Program(new AiStep { Type = "fly_to", Glyph = "не-глиф" });
        var state = AiStateJson.Serialize(new AiState
        {
            Program = program,
            Enabled = true,
            Status = "idle",
        });

        var effects = await new AiMechanic(Codec).OnTickAsync(Runtime(state, world, turn: 1));

        Assert.Empty(effects.OfType<SetCourseEffect>());
        var parsed = AiStateJson.Parse(Assert.Single(effects.OfType<SetStateEffect>()).Json);
        Assert.Equal("blocked", parsed.Status);
        Assert.Contains("Глиф", parsed.Message, StringComparison.Ordinal);
        Assert.Equal(0, parsed.StepIndex);
    }

    [Fact]
    public async Task Built_ship_fly_to_requires_speed_property()
    {
        var world = new FakeWorld(Entity(501, EntityTemplates.PlayerShip, 0, 0));
        var program = Program(new AiStep { Type = "fly_to", Glyph = Glyph(100, 200) });
        var state = AiStateJson.Serialize(new AiState
        {
            Program = program,
            Enabled = true,
            Status = "idle",
        });
        var runtime = Runtime(
            state, world, turn: 1,
            properties: [AiProperty(), CargoProperty("1000")],
            entityId: 501);

        var effects = await new AiMechanic(Codec).OnTickAsync(runtime);

        Assert.Empty(effects.OfType<SetCourseEffect>());
        var after = AiStateOf(effects);
        Assert.Equal("blocked", after.Status);
        Assert.Contains("speed", after.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Built_ship_with_speed_gets_course_for_its_own_entity_id()
    {
        var world = new FakeWorld(Entity(501, EntityTemplates.PlayerShip, 0, 0));
        var program = Program(new AiStep { Type = "fly_to", Glyph = Glyph(100, 200) });
        var state = AiStateJson.Serialize(new AiState
        {
            Program = program,
            Enabled = true,
            Status = "idle",
        });
        var runtime = Runtime(
            state, world, turn: 1,
            properties: [AiProperty(), SpeedProperty(), CargoProperty("1000")],
            entityId: 501);

        var effects = await new AiMechanic(Codec).OnTickAsync(runtime);

        var course = Assert.Single(effects.OfType<SetCourseEffect>());
        Assert.Equal(new EntityId(501), course.Entity);
        Assert.Equal(100, course.TargetX);
        Assert.Equal(200, course.TargetY);
        Assert.Equal("flying", AiStateOf(effects).Status);
    }

    [Fact]
    public async Task Set_course_handler_requires_navigation_repository()
    {
        var handler = new SetCourseEffectHandler();
        var effect = new SetCourseEffect(new EntityId(10), 100, 200);
        var context = new EffectContext();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.ApplyAsync(effect, context, default));

        await handler.RollbackAsync(effect, context, default);
        Assert.Empty(context.AppliedCourses);
    }

    private static AiState AiStateOf(IReadOnlyList<MechanicEffect> effects)
    {
        var saved = Assert.Single(effects.OfType<SetStateEffect>(), item => item.MechanicKey == "ai");
        return AiStateJson.Parse(saved.Json);
    }

    private static MiningState MiningStateOf(IReadOnlyList<MechanicEffect> effects, string key)
    {
        var saved = Assert.Single(effects.OfType<SetStateEffect>(), item => item.MechanicKey == key);
        return MiningStateJson.Parse(saved.Json);
    }

    private static MechanicContext Context(string stateJson) => new()
    {
        Cells = [],
        TotalMass = UInt128.Zero,
        Properties = [],
        Parameters = new Dictionary<string, string>(StringComparer.Ordinal),
        Traits = MaterialTraitRegistry.Default,
        Channel = PropertyChannel.Empty,
        StateJson = stateJson,
    };

    private static MechanicRuntimeContext Runtime(
        string state,
        FakeWorld world,
        long turn,
        IReadOnlyList<GameProperty>? properties = null,
        IReadOnlyList<MaterialFill>? cells = null,
        long entityId = 10)
    {
        var props = properties ?? [AiProperty(), SpeedProperty(), MiningProperty(true), CargoProperty("1000")];
        var materials = cells ?? [];
        var total = materials.Aggregate(UInt128.Zero, (sum, fill) => sum + fill.Mass);
        return new MechanicRuntimeContext
        {
            Context = new MechanicContext
            {
                Cells = materials,
                TotalMass = total,
                Properties = props,
                Parameters = new Dictionary<string, string>(StringComparer.Ordinal),
                Traits = MaterialTraitRegistry.Default,
                Channel = PropertyChannel.Empty,
                StateJson = state,
                Randomizer = Randomizer.Default,
                Seed = (ulong)entityId,
            },
            EntityId = new EntityId((ulong)entityId),
            StateJson = state,
            Turn = turn,
            World = world,
            AllProperties = props,
            AllCells = materials,
            Randomizer = Randomizer.Default,
            Seed = (ulong)entityId,
        };
    }

    private static AiProgram Program(params AiStep[] steps) => new()
    {
        Name = "Тест",
        Steps = steps,
    };

    private static GameProperty AiProperty() => new()
    {
        Id = "prop_ai",
        Title = "ИИ",
        Reader = "ai",
        Substances = [new LedgerId(315)],
    };

    private static GameProperty MiningProperty(bool automatable) => new()
    {
        Id = "prop_mining",
        Title = "Добыча T1",
        Reader = "mining.t1",
        Substances = [new LedgerId(107), new LedgerId(110)],
        Automatable = automatable,
    };

    private static GameProperty SpeedProperty() => new()
    {
        Id = "prop_speed",
        Title = "Скорость",
        Reader = "speed",
        Substances = [new LedgerId(101)],
    };

    private static GameProperty CargoProperty(string capacity) => new()
    {
        Id = "prop_cargo",
        Title = "Трюм",
        Reader = CargoCapacity.Key,
        Substances = [new LedgerId(315)],
        Parameters = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["capacity"] = capacity,
        },
    };

    private static WorldEntityRecord Entity(
        long id,
        string template,
        long x,
        long y,
        long? controller = null) => new()
    {
        Id = id,
        TemplateName = template,
        DisplayName = template + id,
        X = x,
        Y = y,
        ControllerPlayerId = controller,
    };

    private sealed class FakeWorld : IWorldView
    {
        private readonly Dictionary<long, WorldEntityRecord> _entities;
        private readonly Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>> _balances = new();

        public FakeWorld(params WorldEntityRecord[] entities)
        {
            _entities = entities.ToDictionary(entity => entity.Id);
        }

        public FakeWorld WithBalances(long entityId, params (LedgerId Ledger, UInt128 Amount)[] balances)
        {
            _balances[entityId] = balances.ToDictionary(pair => pair.Ledger, pair => pair.Amount);
            return this;
        }

        public Task<WorldEntityRecord?> GetEntityAsync(long entityId, CancellationToken ct = default) =>
            Task.FromResult(_entities.GetValueOrDefault(entityId));

        public Task<bool> IsEntityVisibleAsync(
            long entityId,
            long controllerPlayerId,
            CancellationToken ct = default)
        {
            var visible = controllerPlayerId > 0
                && _entities.TryGetValue(entityId, out var entity)
                && entity.ControllerPlayerId == controllerPlayerId;
            return Task.FromResult(visible);
        }

        public Task<IReadOnlyList<WorldEntityRecord>> FindNearbyAsync(
            long x, long y, long radius, int limit, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<WorldEntityRecord>>([]);

        public Task<IReadOnlyDictionary<LedgerId, UInt128>> GetBalancesAsync(
            long entityId, CancellationToken ct = default)
        {
            if (_balances.TryGetValue(entityId, out var known))
                return Task.FromResult(known);

            return Task.FromResult<IReadOnlyDictionary<LedgerId, UInt128>>(
                new Dictionary<LedgerId, UInt128>());
        }
    }
}
