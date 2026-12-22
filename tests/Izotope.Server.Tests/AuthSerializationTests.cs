using System.Text.Json;
using Izotope.Core.Constants;
using Izotope.Server.Features.Auth;

namespace Izotope.Server.Tests;

/// <summary>
/// Тесты сериализации PlayerMeResponse.
/// </summary>
public sealed class AuthSerializationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    [Fact]
    public void PlayerMeResponse_serializes_entityIds_as_strings()
    {
        var response = new PlayerMeResponse
        {
            PlayerId = new EntityId(42),
            DisplayName = "TestPlayer",
            ShipEntityId = new EntityId(1874),
            KeyPrefix = "izo_a1b2",
        };

        var json = JsonSerializer.Serialize(response, JsonOptions);

        Assert.Contains("\"playerId\":\"42\"", json);
        Assert.Contains("\"displayName\":\"TestPlayer\"", json);
        Assert.Contains("\"shipEntityId\":\"1874\"", json);
        Assert.Contains("\"keyPrefix\":\"izo_a1b2\"", json);
    }

    [Fact]
    public void PlayerMeResponse_round_trip()
    {
        var original = new PlayerMeResponse
        {
            PlayerId = new EntityId(ulong.MaxValue),
            DisplayName = "Player",
            ShipEntityId = new EntityId(999),
            KeyPrefix = "izo_abcd",
        };

        var json = JsonSerializer.Serialize(original, JsonOptions);
        var deserialized = JsonSerializer.Deserialize<PlayerMeResponse>(json, JsonOptions);

        Assert.NotNull(deserialized);
        Assert.Equal(original.PlayerId, deserialized.PlayerId);
        Assert.Equal(original.DisplayName, deserialized.DisplayName);
        Assert.Equal(original.ShipEntityId, deserialized.ShipEntityId);
        Assert.Equal(original.KeyPrefix, deserialized.KeyPrefix);
    }
}