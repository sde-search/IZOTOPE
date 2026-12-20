using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Glyphs;
using Izotope.Server.Features.Mechanics.Mining;

namespace Izotope.Core.Tests;

public class MiningStatusTests
{
    private static readonly GlyphCodec Codec = new("test-glyph-secret");
    private static readonly LedgerId PowerTier1 = new(110);
    private static readonly LedgerId OtherTier1 = new(101);

    [Fact]
    public async Task Status_reports_channel_target_destination_and_progress()
    {
        var miner = Miner(
            slots: Slots((PowerTier1, 500), (OtherTier1, 500)),
            state: "{\"mining.t1\":{\"lastTickTurn\":4,\"progress\":\"250000\"}}");
        var target = Planet(20, 100, 1700);
        var world = new FakeStatusWorld(
            [miner, target],
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
            {
                [10] = Balances((new LedgerId(1), 450)),
                [20] = Balances((PowerTier1, 1000)),
            });
        var attached = new GameProperty[]
        {
            CargoProp("1000"),
            MiningProp(1, ("rate", "50"), ("min_radius_days", "1"), ("max_radius_days", "5")),
        };
        var service = new MiningStatusService(world, Codec);

        var response = await service.BuildAsync(miner, attached);

        Assert.Equal("10", response.EntityId);
        var channel = Assert.Single(response.Channels);
        Assert.Equal("mining.t1", channel.Key);
        Assert.Equal(1, channel.Tier);
        Assert.True(channel.Enabled);
        Assert.True(channel.Covered);
        Assert.Equal(1000, channel.EfficiencyPermille);
        Assert.Equal(110u, channel.PowerSubstance);
        Assert.Equal(500, channel.PowerSharePermille);
        Assert.Equal(3, channel.RadiusDays);
        Assert.Equal(3000, channel.RadiusUnits);
        Assert.Equal(110u, channel.SelectedSubstance);
        Assert.Equal(SubstanceNames.GetName(PowerTier1), channel.SelectedSubstanceName);
        Assert.Equal(12, channel.AllowedSubstances.Count);
        Assert.Contains(channel.AllowedSubstances, option => option.LedgerId == 110 && !string.IsNullOrWhiteSpace(option.Name));
        Assert.Equal("50", channel.NominalRatePerHour);
        Assert.Equal("25000000", channel.EffectiveNumeratorPerHour);
        Assert.Equal("25000", channel.EffectiveRateMilliPerHour);
        Assert.Equal("250000", channel.Progress.Value);
        Assert.Equal(MiningMath.AccumulatorScale, channel.Progress.Scale);
        Assert.Equal(250, channel.Progress.Permille);

        Assert.NotNull(channel.Target);
        Assert.Equal("20", channel.Target.Id);
        Assert.Equal("Планета 20", channel.Target.Name);
        Assert.Equal("Планета 20", channel.Target.DisplayName);
        Assert.Equal(EntityTemplates.RockyPlanet, channel.Target.TemplateName);
        Assert.Equal(Codec.EncodeStable(100, 1700), channel.Target.Glyph);
        Assert.Equal(1500, channel.Target.DistanceUnits);
        Assert.True(channel.Target.InRange);
        Assert.Equal(500, channel.Target.DistanceFactorPermille);

        Assert.Equal("own_cargo", channel.Destination.Kind);
        Assert.Equal("10", channel.Destination.EntityId);
        Assert.True(channel.Destination.Limited);
        Assert.Equal("1000", channel.Destination.Capacity);
        Assert.Equal("450", channel.Destination.Used);
        Assert.Equal("550", channel.Destination.Free);
        Assert.Empty(channel.BlockedReasons);
    }

    [Fact]
    public async Task Status_uses_owner_ship_account_when_cargo_property_is_absent()
    {
        var miner = Miner(
            slots: Slots((PowerTier1, 500), (OtherTier1, 500)),
            controller: 1001);
        var target = Planet(20, 100, 1700);
        var world = new FakeStatusWorld(
            [miner, target],
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
            {
                [20] = Balances((PowerTier1, 1000)),
            },
            new Dictionary<long, long> { [1001] = 99 });
        var attached = new GameProperty[]
        {
            MiningProp(1, ("rate", "50"), ("min_radius_days", "1"), ("max_radius_days", "5")),
        };
        var service = new MiningStatusService(world, Codec);

        var channel = Assert.Single((await service.BuildAsync(miner, attached)).Channels);

        Assert.Equal("owner_ship_account", channel.Destination.Kind);
        Assert.Equal("99", channel.Destination.EntityId);
        Assert.False(channel.Destination.Limited);
        Assert.Null(channel.Destination.Capacity);
        Assert.Null(channel.Destination.Used);
        Assert.Null(channel.Destination.Free);
        Assert.Empty(channel.BlockedReasons);
    }

    [Fact]
    public async Task Status_reports_no_target_and_no_destination_reasons()
    {
        var miner = Miner(
            slots: Slots((PowerTier1, 500), (OtherTier1, 500)),
            controller: null);
        var world = new FakeStatusWorld(
            [miner],
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>());
        var attached = new GameProperty[]
        {
            MiningProp(1, ("rate", "50"), ("min_radius_days", "1"), ("max_radius_days", "5")),
        };
        var service = new MiningStatusService(world, Codec);

        var channel = Assert.Single((await service.BuildAsync(miner, attached)).Channels);

        Assert.Null(channel.Target);
        Assert.Equal("none", channel.Destination.Kind);
        Assert.Null(channel.Destination.EntityId);
        Assert.Equal(["no_target", "no_destination"], channel.BlockedReasons);
        Assert.Equal("0", channel.EffectiveNumeratorPerHour);
    }

    [Fact]
    public async Task Status_reports_out_of_range_reason()
    {
        var miner = Miner(slots: Slots((PowerTier1, 500), (OtherTier1, 500)));
        var target = Planet(20, 100, 3500);
        var world = WorldWithMinerAndTarget(miner, target, (PowerTier1, 1000));
        var attached = new GameProperty[]
        {
            CargoProp(),
            MiningProp(1, ("rate", "50"), ("min_radius_days", "1"), ("max_radius_days", "5")),
        };

        var channel = Assert.Single(
            (await new MiningStatusService(world, Codec).BuildAsync(miner, attached)).Channels);

        Assert.NotNull(channel.Target);
        Assert.False(channel.Target.InRange);
        Assert.Equal(0, channel.Target.DistanceFactorPermille);
        Assert.Equal("0", channel.EffectiveNumeratorPerHour);
        Assert.Equal(["out_of_range"], channel.BlockedReasons);
    }

    [Fact]
    public async Task Status_reports_zero_distance_factor_when_in_range_but_factor_rounds_to_zero()
    {
        var miner = Miner(slots: Slots((PowerTier1, 500), (OtherTier1, 500)));
        // share=500, min=1, max=100 → 50 дней = 50000 ед.; d=49999 → factor=0, но d<R.
        var target = Planet(20, 100, 50199);
        var world = WorldWithMinerAndTarget(miner, target, (PowerTier1, 1000));
        var attached = new GameProperty[]
        {
            CargoProp(),
            MiningProp(
                1,
                ("rate", "50"),
                ("min_radius_days", "1"),
                ("max_radius_days", "100")),
        };

        var channel = Assert.Single(
            (await new MiningStatusService(world, Codec).BuildAsync(miner, attached)).Channels);

        Assert.NotNull(channel.Target);
        Assert.True(channel.Target.InRange);
        Assert.Equal(0, channel.Target.DistanceFactorPermille);
        Assert.Equal(["zero_distance_factor"], channel.BlockedReasons);
    }

    [Fact]
    public async Task Status_reports_target_no_substance_when_tier_substance_missing()
    {
        var miner = Miner(slots: Slots((PowerTier1, 500), (OtherTier1, 500)));
        var target = Planet(20, 100, 1700);
        var world = WorldWithMinerAndTarget(miner, target, (new LedgerId(206), 1000));
        var attached = new GameProperty[]
        {
            CargoProp(),
            MiningProp(1, ("rate", "50"), ("min_radius_days", "1"), ("max_radius_days", "5")),
        };

        var channel = Assert.Single(
            (await new MiningStatusService(world, Codec).BuildAsync(miner, attached)).Channels);

        Assert.NotNull(channel.Target);
        Assert.Equal("20", channel.Target.Id);
        Assert.Equal(["target_no_substance"], channel.BlockedReasons);
        Assert.Equal("0", channel.EffectiveNumeratorPerHour);
        Assert.Equal("0", channel.EffectiveRateMilliPerHour);
    }

    [Fact]
    public async Task Status_reports_no_substance_when_selection_is_missing()
    {
        var miner = Miner(
            slots: Slots((PowerTier1, 500), (OtherTier1, 500)),
            selectedSubstance: 0);
        var target = Planet(20, 100, 700);
        var world = WorldWithMinerAndTarget(miner, target, (PowerTier1, 1000));
        var attached = new GameProperty[]
        {
            CargoProp(),
            MiningProp(1, ("rate", "50"), ("min_radius_days", "1"), ("max_radius_days", "5")),
        };

        var channel = Assert.Single(
            (await new MiningStatusService(world, Codec).BuildAsync(miner, attached)).Channels);

        Assert.Null(channel.SelectedSubstance);
        Assert.Null(channel.SelectedSubstanceName);
        Assert.Contains("no_substance", channel.BlockedReasons);
        Assert.DoesNotContain("target_no_substance", channel.BlockedReasons);
        Assert.Equal("0", channel.EffectiveNumeratorPerHour);
        Assert.Equal("0", channel.EffectiveRateMilliPerHour);
    }

    [Fact]
    public async Task Status_falls_back_to_nearest_target_with_selected_substance()
    {
        var miner = Miner(slots: Slots((PowerTier1, 500), (OtherTier1, 500)));
        var near = Planet(20, 100, 300);
        var far = Planet(21, 100, 600);
        var world = new FakeStatusWorld(
            [miner, near, far],
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
            {
                [10] = Balances(),
                [20] = Balances((new LedgerId(206), 1000)),
                [21] = Balances((PowerTier1, 1000)),
            });
        var attached = new GameProperty[]
        {
            CargoProp(),
            MiningProp(1, ("rate", "50"), ("min_radius_days", "1"), ("max_radius_days", "5")),
        };

        var channel = Assert.Single(
            (await new MiningStatusService(world, Codec).BuildAsync(miner, attached)).Channels);

        Assert.NotNull(channel.Target);
        Assert.Equal("21", channel.Target.Id);
        Assert.True(channel.Target.InRange);
        Assert.Equal(866, channel.Target.DistanceFactorPermille);
        Assert.DoesNotContain("target_no_substance", channel.BlockedReasons);
        Assert.Empty(channel.BlockedReasons);
        Assert.Equal("43300", channel.EffectiveRateMilliPerHour);
    }

    [Fact]
    public async Task Status_reports_cargo_full_when_own_cargo_has_no_free_space()
    {
        var miner = Miner(slots: Slots((PowerTier1, 500), (OtherTier1, 500)));
        var target = Planet(20, 100, 1700);
        var world = new FakeStatusWorld(
            [miner, target],
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
            {
                [10] = Balances((new LedgerId(1), 500)),
                [20] = Balances((PowerTier1, 1000)),
            });
        var attached = new GameProperty[]
        {
            CargoProp("500"),
            MiningProp(1, ("rate", "50"), ("min_radius_days", "1"), ("max_radius_days", "5")),
        };

        var channel = Assert.Single(
            (await new MiningStatusService(world, Codec).BuildAsync(miner, attached)).Channels);

        Assert.Equal("own_cargo", channel.Destination.Kind);
        Assert.Equal("500", channel.Destination.Capacity);
        Assert.Equal("500", channel.Destination.Used);
        Assert.Equal("0", channel.Destination.Free);
        Assert.Equal(["cargo_full"], channel.BlockedReasons);
    }

    [Fact]
    public async Task Status_reports_not_covered_and_zero_rate_reasons()
    {
        var miner = Miner(slots: Slots((new LedgerId(1), 500)));
        var target = Planet(20, 100, 700);
        var world = new FakeStatusWorld(
            [miner, target],
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
            {
                [10] = Balances(),
                [20] = Balances((PowerTier1, 1000)),
            });
        var attached = new GameProperty[]
        {
            CargoProp("1000"),
            MiningProp(1, ("rate", "0"), ("min_radius_days", "1"), ("max_radius_days", "5")),
        };

        var channel = Assert.Single(
            (await new MiningStatusService(world, Codec).BuildAsync(miner, attached)).Channels);

        Assert.False(channel.Covered);
        Assert.Equal(["not_covered", "zero_rate"], channel.BlockedReasons);
    }

    [Fact]
    public async Task Status_is_read_only_and_returns_empty_channels_without_mining_properties()
    {
        var miner = Miner(slots: Slots((PowerTier1, 500), (OtherTier1, 500)));
        var target = Planet(20, 100, 1700);
        var balances = new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
        {
            [10] = Balances((new LedgerId(1), 450)),
            [20] = Balances((PowerTier1, 1000)),
        };
        var world = new FakeStatusWorld([miner, target], balances);
        var attached = new GameProperty[] { CargoProp() };

        var response = await new MiningStatusService(world, Codec).BuildAsync(miner, attached);

        Assert.Equal("10", response.EntityId);
        Assert.Empty(response.Channels);
        Assert.Equal(new UInt128(0, 450), balances[10][new LedgerId(1)]);
        Assert.Equal(new UInt128(0, 1000), balances[20][PowerTier1]);
    }

    [Fact]
    public async Task Status_reports_channel_enabled_flag_from_state()
    {
        var miner = Miner(
            slots: Slots((PowerTier1, 500), (OtherTier1, 500)),
            state: "{\"mining.t1\":{\"lastTickTurn\":4,\"progress\":\"250000\",\"enabled\":false}}");
        var target = Planet(20, 100, 1700);
        var world = WorldWithMinerAndTarget(miner, target, (PowerTier1, 1000));
        var attached = new GameProperty[]
        {
            CargoProp(),
            MiningProp(1, ("rate", "50"), ("min_radius_days", "1"), ("max_radius_days", "5")),
        };

        var channel = Assert.Single(
            (await new MiningStatusService(world, Codec).BuildAsync(miner, attached)).Channels);

        Assert.False(channel.Enabled);
        Assert.Equal("250000", channel.Progress.Value);
        Assert.Contains("disabled", channel.BlockedReasons);
        Assert.Equal("0", channel.EffectiveNumeratorPerHour);
        Assert.Equal("0", channel.EffectiveRateMilliPerHour);
    }

    [Fact]
    public void Target_status_has_no_raw_coordinates()
    {
        Assert.Null(typeof(MiningTargetStatus).GetProperty("X"));
        Assert.Null(typeof(MiningTargetStatus).GetProperty("Y"));
        Assert.NotNull(typeof(MiningTargetStatus).GetProperty("Glyph"));
    }

    private static FakeStatusWorld WorldWithMinerAndTarget(
        WorldEntityRecord miner,
        WorldEntityRecord target,
        (LedgerId Ledger, ulong Amount) targetBalance) =>
        new(
            [miner, target],
            new Dictionary<long, IReadOnlyDictionary<LedgerId, UInt128>>
            {
                [10] = Balances(),
                [target.Id] = Balances(targetBalance),
            });

    private static Dictionary<string, string> Parameters(params (string Key, string Value)[] values) =>
        values.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

    private static Dictionary<LedgerId, UInt128> Balances(
        params (LedgerId Ledger, ulong Amount)[] values) =>
        values.ToDictionary(
            pair => pair.Ledger,
            pair => new UInt128(0, pair.Amount));

    private static string Slots(params (LedgerId Ledger, ulong Mass)[] cells)
    {
        var materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal);
        var index = 0;
        foreach (var (ledger, mass) in cells)
            materials[$"n{++index}"] = new MaterialFill(ledger, new UInt128(0, mass));
        return BlueprintSerializer.Serialize(new SlotNode
        {
            BlueprintId = "bp_test",
            Materials = materials,
        });
    }

    private static GameProperty CargoProp(string capacity = "1000") =>
        new()
        {
            Id = "prop_cargo",
            Title = "Трюм",
            Reader = "cargo",
            Substances = [new LedgerId(1)],
            Parameters = Parameters(("capacity", capacity)),
        };

    private static GameProperty MiningProp(
        int tier,
        params (string Key, string Value)[] parameters) =>
        new()
        {
            Id = "prop_mining",
            Title = "Добыча",
            Reader = MiningSettings.KeyForTier(tier),
            Substances = [PowerTier1, OtherTier1],
            Parameters = Parameters(
                [("power_substance", "110"), .. parameters]),
        };

    private static WorldEntityRecord Miner(
        long id = 10,
        long x = 100,
        long y = 200,
        long? controller = 1001,
        string slots = "",
        string state = "{}",
        uint selectedSubstance = 110) =>
        new()
        {
            Id = id,
            TemplateName = EntityTemplates.PlayerShip,
            DisplayName = $"Добытчик {id}",
            X = x,
            Y = y,
            SlotsJson = slots,
            State = WithSelected(state, selectedSubstance),
            ControllerPlayerId = controller,
        };

    private static string WithSelected(string state, uint selected)
    {
        if (selected == 0)
            return state;
        var injection = "\"selectedSubstance\":" + selected.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var trimmed = state.Trim();
        if (trimmed.Length <= 2)
            return "{\"mining.t1\":{" + injection + "}}";
        const string needle = "\"mining.t1\":{";
        var index = trimmed.IndexOf(needle, StringComparison.Ordinal);
        if (index < 0)
            return state;
        var insertAt = index + needle.Length;
        var rest = trimmed[insertAt..];
        if (rest.Contains("\"selectedSubstance\"", StringComparison.Ordinal))
            return trimmed;
        return trimmed[..insertAt] + injection + "," + rest;
    }

    private static WorldEntityRecord Planet(long id, long x, long y, long? controller = null) =>
        new()
        {
            Id = id,
            TemplateName = EntityTemplates.RockyPlanet,
            DisplayName = $"Планета {id}",
            X = x,
            Y = y,
            ControllerPlayerId = controller,
        };

    private sealed class FakeStatusWorld : IWorldView
    {
        private readonly IReadOnlyDictionary<long, long> _playerShips;

        public FakeStatusWorld(
            IReadOnlyList<WorldEntityRecord> nearby,
            IReadOnlyDictionary<long, IReadOnlyDictionary<LedgerId, UInt128>> balances,
            IReadOnlyDictionary<long, long>? playerShips = null)
        {
            Nearby = nearby;
            Balances = balances;
            _playerShips = playerShips ?? new Dictionary<long, long>();
        }

        public IReadOnlyList<WorldEntityRecord> Nearby { get; }
        public IReadOnlyDictionary<long, IReadOnlyDictionary<LedgerId, UInt128>> Balances { get; }

        public Task<WorldEntityRecord?> GetEntityAsync(long entityId, CancellationToken ct = default) =>
            Task.FromResult<WorldEntityRecord?>(
                Nearby.FirstOrDefault(entity => entity.Id == entityId));

        public Task<IReadOnlyList<WorldEntityRecord>> FindNearbyAsync(
            long x,
            long y,
            long radius,
            int limit,
            CancellationToken ct = default)
        {
            var results = Nearby
                .Where(entity => InBox(entity, x, y, radius))
                .OrderBy(entity => MiningMath.DistanceSquared(x, y, entity.X, entity.Y))
                .ThenBy(entity => entity.Id)
                .Take(limit)
                .ToList();
            return Task.FromResult<IReadOnlyList<WorldEntityRecord>>(results);
        }

        public Task<WorldEntityRecord?> FindNearestAllowedTargetAsync(
            long minerId,
            long x,
            long y,
            long radius,
            string targetFilter,
            long? minerControllerId,
            LedgerId? substance = null,
            CancellationToken ct = default)
        {
            var best = Nearby
                .Where(entity => entity.Id != minerId)
                .Where(entity => MiningMath.IsAllowedTarget(
                    targetFilter,
                    entity.TemplateName,
                    entity.ControllerPlayerId,
                    minerControllerId))
                .Where(entity => radius <= 0 || InBox(entity, x, y, radius))
                .Where(entity => substance == null
                    || (Balances.TryGetValue(entity.Id, out var balances)
                        && balances.GetValueOrDefault(substance.Value) > UInt128.Zero))
                .OrderBy(entity => MiningMath.DistanceSquared(x, y, entity.X, entity.Y))
                .ThenBy(entity => entity.Id)
                .FirstOrDefault();
            return Task.FromResult(best);
        }

        private static bool InBox(WorldEntityRecord entity, long x, long y, long radius)
        {
            if (radius <= 0)
                return entity.X == x && entity.Y == y;

            var minX = ClampToLong((Int128)x - radius);
            var maxX = ClampToLong((Int128)x + radius);
            var minY = ClampToLong((Int128)y - radius);
            var maxY = ClampToLong((Int128)y + radius);
            return entity.X >= minX && entity.X <= maxX
                && entity.Y >= minY && entity.Y <= maxY;
        }

        private static long ClampToLong(Int128 value) =>
            value < long.MinValue ? long.MinValue
            : value > long.MaxValue ? long.MaxValue
            : (long)value;

        public Task<IReadOnlyDictionary<LedgerId, UInt128>> GetBalancesAsync(
            long entityId,
            CancellationToken ct = default) =>
            Task.FromResult(
                Balances.TryGetValue(entityId, out var value)
                    ? value
                    : (IReadOnlyDictionary<LedgerId, UInt128>)new Dictionary<LedgerId, UInt128>());

        public Task<long?> FindPlayerShipIdAsync(
            long controllerPlayerId,
            CancellationToken ct = default) =>
            Task.FromResult(
                _playerShips.TryGetValue(controllerPlayerId, out var shipId)
                    ? shipId
                    : (long?)null);
    }
}
