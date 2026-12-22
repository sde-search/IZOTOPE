using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Mechanics;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Features.Mechanics;
using Izotope.Server.Features.Properties.Mechanics;
using Izotope.Server.Features.Turns;
using Izotope.Server.Services;

namespace Izotope.Server.Tests;

public class MechanicsFrameworkTests
{
    [Fact]
    public void Registry_finds_mechanics_by_key_and_describes_commands()
    {
        var registry = new MechanicRegistry([new SpeedMechanic()]);

        Assert.NotNull(registry.Find("speed"));
        Assert.NotNull(registry.Find(" SPEED "));
        var description = registry.Describe().Single();
        Assert.Equal("speed", description.GetType().GetProperty("key")!.GetValue(description));
    }

    [Fact]
    public void Effect_executor_applies_in_order_and_rolls_back_on_error()
    {
        var applied = new List<string>();
        var rolledBack = new List<string>();
        var first = new RecordingHandler(typeof(SetStateEffect), "first", applied, rolledBack);
        var second = new ThrowingHandler(typeof(EmitEventEffect), "second", applied, rolledBack);
        var executor = new EffectExecutor([first, second]);

        var effects = new MechanicEffect[]
        {
            new SetStateEffect(new EntityId(10), "test", "{}"),
            new EmitEventEffect("test", "boom", null),
        };

        Assert.Throws<InvalidOperationException>(() =>
            executor.ExecuteAsync(effects, new EffectContext()).GetAwaiter().GetResult());

        Assert.Equal(["first", "second"], applied);
        Assert.Equal(["first"], rolledBack);
    }

    [Fact]
    public void Command_schema_validates_required_and_typed_fields()
    {
        var command = new TestCommandMechanic();
        var fields = new Dictionary<string, string>
        {
            ["count"] = "abc",
            ["entity"] = "not-a-number",
        };

        var errors = MechanicCommandValidation.Validate(command, fields);

        Assert.Contains(errors, e => e.Contains("обязательно", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("целое", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("EntityId", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Turn_phase_invokes_mechanic_and_applies_state_and_event_effects()
    {
        var node = new SlotNode
        {
            BlueprintId = "bp_test",
            Materials = new Dictionary<string, MaterialFill>
            {
                ["n1"] = new(SubstanceLedgers.Protium, new UInt128(0, 100)),
            },
        };
        var entity = new WorldEntityRecord
        {
            Id = 10,
            TemplateName = EntityTemplates.Planet,
            DisplayName = "P",
            SlotsJson = BlueprintSerializer.Serialize(node),
            Properties = ["prop_x"],
            State = "{}",
        };
        var store = new FakeStore(entity);
        var path = Path.Combine(Path.GetTempPath(), "izotope-mech-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path,
                """
                [{"id":"prop_x","title":"Тест","reader":"test_turn","substances":[101]}]
                """);
            var propertyStore = new PropertyFileStore(path);
            var mechanic = new TestTurnMechanic();
            var applied = new List<string>();
            var executor = new EffectExecutor(
            [
                new RecordingHandler(typeof(SetStateEffect), "state", applied, []),
                new RecordingHandler(typeof(EmitEventEffect), "event", applied, []),
            ]);
            var phase = new MechanicTurnPhase(
                new MechanicRegistry([mechanic]),
                executor,
                store,
                properties: propertyStore,
                worldView: new FakeWorldView());

            await phase.ExecuteAsync(new TurnTickContext(7));

            Assert.True(mechanic.Called);
            Assert.Equal(["state", "event"], applied);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private sealed class RecordingHandler : IEffectHandler
    {
        private readonly string _name;
        private readonly List<string> _applied;
        private readonly List<string> _rolledBack;

        public RecordingHandler(Type type, string name, List<string> applied, List<string> rolledBack)
        {
            EffectType = type;
            _name = name;
            _applied = applied;
            _rolledBack = rolledBack;
        }

        public Type EffectType { get; }
        public Task ApplyAsync(MechanicEffect effect, EffectContext context, CancellationToken ct)
        {
            _applied.Add(_name);
            return Task.CompletedTask;
        }

        public Task RollbackAsync(MechanicEffect effect, EffectContext context, CancellationToken ct)
        {
            _rolledBack.Add(_name);
            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingHandler : IEffectHandler
    {
        private readonly string _name;
        private readonly List<string> _applied;
        private readonly List<string> _rolledBack;

        public ThrowingHandler(Type type, string name, List<string> applied, List<string> rolledBack)
        {
            EffectType = type;
            _name = name;
            _applied = applied;
            _rolledBack = rolledBack;
        }

        public Type EffectType { get; }
        public Task ApplyAsync(MechanicEffect effect, EffectContext context, CancellationToken ct)
        {
            _applied.Add(_name);
            throw new InvalidOperationException("boom");
        }

        public Task RollbackAsync(MechanicEffect effect, EffectContext context, CancellationToken ct)
        {
            _rolledBack.Add(_name);
            return Task.CompletedTask;
        }
    }

    private sealed class TestCommandMechanic : ICommandMechanic
    {
        public string Key => "cmd";
        public string Title => "Команда";
        public string Description => "";
        public IReadOnlyList<MechanicParameter> Parameters => [];
        public IReadOnlyList<CommandField> CommandSchema =>
        [
            new() { Name = "name", Title = "Имя", Kind = CommandFieldKind.Text, Required = true },
            new() { Name = "count", Title = "Количество", Kind = CommandFieldKind.Number, Required = true },
            new() { Name = "entity", Title = "Сущность", Kind = CommandFieldKind.Entity, Required = true },
        ];
        public MechanicResult Evaluate(MechanicContext context) => MechanicResult.Number(0, "");
        public IReadOnlyList<MechanicEffect> Execute(MechanicCommandContext context) => [];
    }

    private sealed class TestTurnMechanic : ITurnMechanic
    {
        public bool Called { get; private set; }
        public string Key => "test_turn";
        public string Title => "Тест";
        public string Description => "";
        public IReadOnlyList<MechanicParameter> Parameters => [];
        public MechanicResult Evaluate(MechanicContext context) => MechanicResult.Number(0, "");
        public IReadOnlyList<MechanicEffect> OnTick(MechanicRuntimeContext context)
        {
            Called = true;
            return
            [
                new SetStateEffect(context.EntityId, Key, "{\"tick\":1}"),
                new EmitEventEffect("test", "tick", context.EntityId),
            ];
        }
    }

    private sealed class FakeStore : IMechanicEntityStore
    {
        private readonly List<WorldEntityRecord> _entities;
        public FakeStore(WorldEntityRecord entity) => _entities = [entity];
        public Task<IReadOnlyList<WorldEntityRecord>> GetEntitiesWithPropertiesAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<WorldEntityRecord>>(_entities);
        public Task UpdateMechanicStateAsync(long entityId, string mechanicKey, string json, CancellationToken ct = default) =>
            Task.CompletedTask;
        public Task<string> GetMechanicStateAsync(long entityId, string mechanicKey, CancellationToken ct = default) =>
            Task.FromResult("{}");
    }

    private sealed class FakeWorldView : IWorldView
    {
        public Task<WorldEntityRecord?> GetEntityAsync(long entityId, CancellationToken ct = default) =>
            Task.FromResult<WorldEntityRecord?>(null);
        public Task<IReadOnlyList<WorldEntityRecord>> FindNearbyAsync(
            long x, long y, long radius, int limit, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<WorldEntityRecord>>([]);

        public Task<IReadOnlyDictionary<LedgerId, UInt128>> GetBalancesAsync(
            long entityId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<LedgerId, UInt128>>(
                new Dictionary<LedgerId, UInt128>());
    }
}
