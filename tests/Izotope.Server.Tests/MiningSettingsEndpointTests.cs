using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Server.Features.Mechanics.Mining;
using Izotope.Server.Models;
using Microsoft.AspNetCore.Http;

namespace Izotope.Server.Tests;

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
    public void ValidateRequest_requires_enabled_or_substance()
    {
        var missing = MiningSettingsEndpoint.ValidateRequest(null, hasSubstance: false);
        Assert.NotNull(missing);
        Assert.Equal(400, Assert.IsAssignableFrom<IStatusCodeHttpResult>(missing).StatusCode);
        Assert.Null(MiningSettingsEndpoint.ValidateRequest(true, hasSubstance: false));
        Assert.Null(MiningSettingsEndpoint.ValidateRequest(false, hasSubstance: false));
        Assert.Null(MiningSettingsEndpoint.ValidateRequest(null, hasSubstance: true));
        Assert.Null(MiningSettingsEndpoint.ValidateRequest(true, hasSubstance: true));
    }

    [Fact]
    public void TryReadSubstance_accepts_number_string_null_and_rejects_bad_values()
    {
        Assert.True(MiningSettingsEndpoint.TryReadSubstance(JsonDocument.Parse("101").RootElement, out var number, out _));
        Assert.Equal(101u, number);
        Assert.True(MiningSettingsEndpoint.TryReadSubstance(JsonDocument.Parse("\"206\"").RootElement, out var text, out _));
        Assert.Equal(206u, text);
        Assert.True(MiningSettingsEndpoint.TryReadSubstance(JsonDocument.Parse("null").RootElement, out var cleared, out _));
        Assert.Null(cleared);
        Assert.True(MiningSettingsEndpoint.TryReadSubstance(JsonDocument.Parse("\"\"").RootElement, out var blank, out _));
        Assert.Null(blank);

        foreach (var bad in new[] { "0", "-1", "\"abc\"", "true" })
        {
            Assert.False(MiningSettingsEndpoint.TryReadSubstance(
                JsonDocument.Parse(bad).RootElement, out _, out var error));
            Assert.Contains("substance", error);
        }
    }

    [Fact]
    public void ValidateSubstance_enforces_strict_tier_slag_and_presence_of_channel()
    {
        Assert.Null(MiningSettingsEndpoint.ValidateSubstance(101, ["mining.t1"], out var key));
        Assert.Equal("mining.t1", key);

        var slag = MiningSettingsEndpoint.ValidateSubstance(216, ["mining.t2"], out _);
        Assert.Equal(400, StatusOf(slag));
        var slagError = ErrorText(slag);
        Assert.Contains("шлак", slagError);

        var tierZero = MiningSettingsEndpoint.ValidateSubstance(1, ["mining.t1"], out _);
        Assert.Equal(400, StatusOf(tierZero));

        var unknown = MiningSettingsEndpoint.ValidateSubstance(999, ["mining.t1"], out _);
        Assert.Equal(400, StatusOf(unknown));

        var missingChannel = MiningSettingsEndpoint.ValidateSubstance(206, ["mining.t1"], out _);
        Assert.Equal(400, StatusOf(missingChannel));
        Assert.Contains("mining.t2", ErrorText(missingChannel));

        var foreignTier = MiningSettingsEndpoint.ValidateSubstance(206, ["mining.t1"], out _);
        Assert.Equal(400, StatusOf(foreignTier));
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
    public void BuildEnabledStates_disables_and_reenables_preserving_progress_and_substance()
    {
        var entity = new WorldEntityRecord
        {
            Id = 20,
            State = "{\"mining.t1\":{\"lastTickTurn\":4,\"progress\":\"250000\",\"selectedSubstance\":101}}",
        };

        var disabled = MiningSettingsEndpoint.BuildEnabledStates(entity, ["mining.t1"], false);
        var (key, json) = Assert.Single(disabled);
        Assert.Equal("mining.t1", key);
        Assert.Contains("\"enabled\":false", json);
        Assert.Contains("\"selectedSubstance\":101", json);
        Assert.Equal(
            new MiningState(4, new UInt128(0, 250000), false, 101),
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
        Assert.Contains("\"selectedSubstance\":101", enabledJson);
        Assert.Equal(
            new MiningState(4, new UInt128(0, 250000), true, 101),
            MiningStateJson.Parse(enabledJson));
    }

    [Fact]
    public void BuildStates_sets_substance_only_on_matching_tier_channel()
    {
        var entity = new WorldEntityRecord
        {
            Id = 20,
            State = "{\"mining.t1\":{\"lastTickTurn\":2,\"progress\":\"10\",\"selectedSubstance\":101},\"mining.t2\":{\"lastTickTurn\":3,\"progress\":\"20\"}}",
        };

        var states = MiningSettingsEndpoint.BuildStates(
            entity, ["mining.t1", "mining.t2"], enabled: null, hasSubstance: true,
            substance: 206, targetKey: "mining.t2");
        var byKey = states.ToDictionary(pair => pair.Key, pair => MiningStateJson.Parse(pair.Json));

        Assert.Equal(101u, byKey["mining.t1"].SelectedSubstance);
        Assert.Equal(206u, byKey["mining.t2"].SelectedSubstance);
        Assert.Equal(3, byKey["mining.t2"].LastTickTurn);
        Assert.Equal(new UInt128(0, 20), byKey["mining.t2"].Progress);
    }

    [Fact]
    public void BuildStates_clears_substance_only_on_target_key()
    {
        var entity = new WorldEntityRecord
        {
            Id = 20,
            State = "{\"mining.t1\":{\"selectedSubstance\":101,\"enabled\":false},\"mining.t2\":{\"selectedSubstance\":206}}",
        };

        var states = MiningSettingsEndpoint.BuildStates(
            entity, ["mining.t1", "mining.t2"], enabled: null, hasSubstance: true,
            substance: null, targetKey: "mining.t1");
        var byKey = states.ToDictionary(pair => pair.Key, pair => MiningStateJson.Parse(pair.Json));

        Assert.Null(byKey["mining.t1"].SelectedSubstance);
        Assert.Equal(206u, byKey["mining.t2"].SelectedSubstance);
        Assert.False(byKey["mining.t1"].Enabled);
    }

    [Fact]
    public void ResolveSubstanceTarget_requires_key_when_clearing()
    {
        var missing = MiningSettingsEndpoint.ResolveSubstanceTarget(null, null, ["mining.t1"], out _);
        Assert.Equal(400, Assert.IsAssignableFrom<IStatusCodeHttpResult>(missing!).StatusCode);

        Assert.Null(MiningSettingsEndpoint.ResolveSubstanceTarget(null, "mining.t1", ["mining.t1"], out var key));
        Assert.Equal("mining.t1", key);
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

    private static string ErrorText(IResult? result) =>
        result is IValueHttpResult { Value: { } value }
            ? value.GetType().GetProperty("error")?.GetValue(value) as string ?? ""
            : "";

    private static GameProperty Property(string id, string reader) => new()
    {
        Id = id,
        Title = id,
        Reader = reader,
        Substances = [new LedgerId(315)],
    };
}
