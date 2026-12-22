using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics.Ai;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Server.Features.Mechanics.Ai;
using Izotope.Server.Models;
using Microsoft.AspNetCore.Http;

namespace Izotope.Core.Tests;

public class AiEndpointTests
{
    private static readonly GlyphCodec Codec = new("test-glyph-secret");

    private static readonly AuthenticatedPlayer Player = new()
    {
        PlayerId = 1001,
        ShipEntityId = 10,
        DisplayName = "Пилот",
    };

    [Theory]
    [InlineData("123", 123)]
    [InlineData(" 42 ", 42)]
    [InlineData("9223372036854775807", long.MaxValue)]
    public void TryParseEntityId_accepts_valid_ids(string raw, long expected)
    {
        Assert.True(AiEndpointRules.TryParseEntityId(raw, out var id));
        Assert.Equal(expected, id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("abc")]
    [InlineData("9223372036854775808")]
    [InlineData("18446744073709551616")]
    public void TryParseEntityId_rejects_invalid_ids(string? raw)
    {
        Assert.False(AiEndpointRules.TryParseEntityId(raw, out var id));
        Assert.Equal(0, id);
    }

    [Fact]
    public void CheckEntityAccess_returns_404_403_or_null()
    {
        var missing = AiEndpointRules.CheckEntityAccess(null, 20, Player);
        Assert.Equal(404, StatusOf(missing));

        var foreign = AiEndpointRules.CheckEntityAccess(
            Entity(20, controllerPlayerId: 1002), 20, Player);
        Assert.Equal(403, StatusOf(foreign));

        var ownShip = AiEndpointRules.CheckEntityAccess(
            Entity(10, controllerPlayerId: 1002), 10, Player);
        Assert.Null(ownShip);

        var ownController = AiEndpointRules.CheckEntityAccess(
            Entity(20, controllerPlayerId: 1001), 20, Player);
        Assert.Null(ownController);
    }

    [Fact]
    public void HasAiProperty_checks_normalized_reader()
    {
        Assert.True(AiEndpointRules.HasAiProperty([Property("ai")]));
        Assert.True(AiEndpointRules.HasAiProperty([Property(" AI ")]));
        Assert.False(AiEndpointRules.HasAiProperty([Property("mining.t1")]));
        Assert.False(AiEndpointRules.HasAiProperty([]));
    }

    [Fact]
    public void ValidateMineSteps_reports_missing_or_non_automatable_property()
    {
        var steps = new AiStep[] { new() { Type = "mine", Property = "mining.t1" } };

        var missing = AiEndpointRules.ValidateMineSteps(steps, [Property("ai")]).ToList();
        Assert.Contains(missing, error => error.Contains("нет свойства", StringComparison.Ordinal));

        var notAutomatable = AiEndpointRules
            .ValidateMineSteps(steps, [MiningProperty(false)])
            .ToList();
        Assert.Contains(notAutomatable, error => error.Contains("Доступно для ИИ", StringComparison.Ordinal));

        Assert.Empty(AiEndpointRules.ValidateMineSteps(steps, [MiningProperty(true)]));
        Assert.Empty(AiEndpointRules.ValidateMineSteps(
            [new AiStep { Type = "wait", Hours = 1 }], []));
    }

    [Fact]
    public void ValidateFlyToSteps_requires_readable_glyph()
    {
        var valid = new AiStep[]
        {
            new() { Type = "fly_to", Glyph = Codec.EncodeStable(10, 20) },
            new() { Type = "wait", Hours = 1 },
        };
        Assert.Empty(AiEndpointRules.ValidateFlyToSteps(valid, Codec));

        var invalid = new AiStep[]
        {
            new() { Type = "fly_to", Glyph = "" },
            new() { Type = "fly_to", Glyph = "не глиф" },
        };
        var errors = AiEndpointRules.ValidateFlyToSteps(invalid, Codec).ToList();
        Assert.Equal(2, errors.Count);
        Assert.All(errors, error => Assert.Contains("Глиф не читается", error, StringComparison.Ordinal));

        var entityGlyph = new AiStep[] { new() { Type = "fly_to", Glyph = Codec.EncodeEntity(40) } };
        Assert.Empty(AiEndpointRules.ValidateFlyToSteps(entityGlyph, Codec));
    }

    [Fact]
    public void DescribeStatus_returns_fly_to_glyph_without_raw_coordinates()
    {
        var glyph = Codec.EncodeStable(10, 20);
        var state = new AiState
        {
            Program = new AiProgram
            {
                Name = "Бот",
                Steps = [new AiStep { Type = "fly_to", Glyph = glyph }],
            },
            Enabled = true,
            StepIndex = 0,
            Status = "flying",
        };

        var json = Json(AiStatusDescriber.DescribeStatus(10, [Property("ai")], state));
        var step = json.GetProperty("currentStep");
        Assert.Equal("fly_to", step.GetProperty("type").GetString());
        Assert.Equal(glyph, step.GetProperty("glyph").GetString());
        Assert.False(step.TryGetProperty("x", out _));
        Assert.False(step.TryGetProperty("y", out _));
    }

    [Fact]
    public void DescribeStatus_reports_mine_action_only_for_automatable_mining()
    {
        var state = new AiState
        {
            Program = new AiProgram
            {
                Name = "Бот",
                Steps =
                [
                    new AiStep { Type = "wait", Hours = 1 },
                    new AiStep { Type = "mine", Property = "mining.t1" },
                ],
            },
            Enabled = true,
            StepIndex = 1,
            Status = "mining",
        };

        var withMine = Json(AiStatusDescriber.DescribeStatus(
            10, [Property("ai"), MiningProperty(true)], state));
        Assert.Equal("10", withMine.GetProperty("entityId").GetString());
        Assert.True(withMine.GetProperty("hasAiProperty").GetBoolean());
        Assert.Equal(2, withMine.GetProperty("stepsTotal").GetInt32());
        Assert.Equal("mine", withMine.GetProperty("currentStep").GetProperty("type").GetString());
        Assert.Equal(1, withMine.GetProperty("automatableProperties").GetArrayLength());
        Assert.Equal(
            "mining.t1",
            withMine.GetProperty("automatableProperties")[0].GetProperty("reader").GetString());
        var actions = withMine.GetProperty("availableActions").EnumerateArray()
            .Select(item => item.GetString()).ToList();
        Assert.Contains("mine", actions);
        Assert.Contains("fly_to", actions);
        Assert.Contains("wait", actions);

        var withoutMine = Json(AiStatusDescriber.DescribeStatus(
            10, [Property("ai"), MiningProperty(false)], state));
        Assert.True(withoutMine.GetProperty("hasAiProperty").GetBoolean());
        Assert.Equal(0, withoutMine.GetProperty("automatableProperties").GetArrayLength());
        var noMineActions = withoutMine.GetProperty("availableActions").EnumerateArray()
            .Select(item => item.GetString()).ToList();
        Assert.DoesNotContain("mine", noMineActions);

        var noAi = Json(AiStatusDescriber.DescribeStatus(10, [MiningProperty(false)], new AiState()));
        Assert.False(noAi.GetProperty("hasAiProperty").GetBoolean());
        Assert.Equal(0, noAi.GetProperty("stepsTotal").GetInt32());
        Assert.Equal(JsonValueKind.Null, noAi.GetProperty("currentStep").ValueKind);
    }

    [Fact]
    public void HasIdempotencyKey_requires_non_blank_header()
    {
        var withKey = new DefaultHttpContext();
        withKey.Request.Headers["Idempotency-Key"] = "key-1";
        Assert.True(AiEndpointRules.HasIdempotencyKey(withKey));

        var blank = new DefaultHttpContext();
        blank.Request.Headers["Idempotency-Key"] = "   ";
        Assert.False(AiEndpointRules.HasIdempotencyKey(blank));

        Assert.False(AiEndpointRules.HasIdempotencyKey(new DefaultHttpContext()));
    }

    private static int StatusOf(IResult? result) =>
        result is IStatusCodeHttpResult status ? status.StatusCode ?? 0 : 0;

    private static JsonElement Json(object value) =>
        JsonSerializer.SerializeToElement(
            value, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

    private static WorldEntityRecord Entity(long id, long controllerPlayerId) => new()
    {
        Id = id,
        TemplateName = "Ship",
        DisplayName = "Корабль",
        ControllerPlayerId = controllerPlayerId,
    };

    private static GameProperty Property(string reader) => new()
    {
        Id = "prop_" + reader.Trim().ToLowerInvariant().Replace('.', '_'),
        Title = reader,
        Reader = reader,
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
}
