using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Storage;
using Izotope.Server.Features.Mechanics.Mining;
using Izotope.Server.Models;
using Microsoft.AspNetCore.Http;

namespace Izotope.Core.Tests;

public class MiningSettingsEndpointTests
{
    private static readonly AuthenticatedPlayer Player = new()
    {
        PlayerId = 1001,
        ShipEntityId = 10,
        DisplayName = "Пилот",
    };

    [Fact]
    public void Idempotency_key_is_required()
    {
        Assert.False(MiningSettingsEndpoint.HasIdempotencyKey(new DefaultHttpContext()));

        var context = new DefaultHttpContext();
        context.Request.Headers["Idempotency-Key"] = "key-1";
        Assert.True(MiningSettingsEndpoint.HasIdempotencyKey(context));
    }

    [Fact]
    public void ValidateEnabled_rejects_missing_value()
    {
        var missing = MiningSettingsEndpoint.ValidateEnabled(null);
        Assert.NotNull(missing);
        Assert.Equal(400, Assert.IsAssignableFrom<IStatusCodeHttpResult>(missing).StatusCode);
        Assert.Null(MiningSettingsEndpoint.ValidateEnabled(true));
        Assert.Null(MiningSettingsEndpoint.ValidateEnabled(false));
    }

    [Fact]
    public void MiningKeys_returns_distinct_mining_tiers_only()
    {
        var attached = new GameProperty[]
        {
            Property("prop_speed", "speed"),
            Property("prop_m1", " MINING.T1 "),
            Property("prop_m1_dup", "mining.t1"),
            Property("prop_m2", "mining.t2"),
            Property("prop_empty", ""),
            Property("prop_ai", "ai"),
        };

        var keys = MiningSettingsEndpoint.MiningKeys(attached);

        Assert.Equal(["mining.t1", "mining.t2"], keys);
    }

    [Fact]
    public void BuildEnabledStates_disables_and_reenables_preserving_progress()
    {
        var entity = new WorldEntityRecord
        {
            Id = 20,
            State = "{\"mining.t1\":{\"lastTickTurn\":4,\"progress\":\"250000\"}}",
        };

        var disabled = MiningSettingsEndpoint.BuildEnabledStates(entity, ["mining.t1"], false);
        var (key, json) = Assert.Single(disabled);
        Assert.Equal("mining.t1", key);
        Assert.Contains("\"enabled\":false", json);
        Assert.Equal(
            new MiningState(4, new UInt128(0, 250000), false),
            MiningStateJson.Parse(json));

        var afterDisable = new WorldEntityRecord
        {
            Id = 20,
            State = "{\"mining.t1\":" + json + "}",
        };
        var reenabled = MiningSettingsEndpoint.BuildEnabledStates(
            afterDisable, ["mining.t1"], true);
        var (_, enabledJson) = Assert.Single(reenabled);
        Assert.DoesNotContain("enabled", enabledJson);
        Assert.Equal(
            new MiningState(4, new UInt128(0, 250000), true),
            MiningStateJson.Parse(enabledJson));
    }

    [Fact]
    public void MiningKeys_is_empty_without_mining_property()
    {
        Assert.Empty(MiningSettingsEndpoint.MiningKeys([Property("prop_ai", "ai")]));
    }

    [Fact]
    public void Entity_access_matches_existing_rules()
    {
        var foreign = new WorldEntityRecord
        {
            Id = 20,
            TemplateName = EntityTemplates.Base,
            ControllerPlayerId = 1002,
        };

        Assert.Equal(403, StatusOf(MiningEndpoints.CheckEntityAccess(20, Player, foreign)));
        Assert.Null(MiningEndpoints.CheckEntityAccess(20, Player, new WorldEntityRecord
        {
            Id = 20,
            ControllerPlayerId = 1001,
        }));
    }

    private static int StatusOf(IResult? result) =>
        result is IStatusCodeHttpResult status ? status.StatusCode ?? 0 : 0;

    private static GameProperty Property(string id, string reader) => new()
    {
        Id = id,
        Title = id,
        Reader = reader,
        Substances = [new LedgerId(315)],
    };
}
