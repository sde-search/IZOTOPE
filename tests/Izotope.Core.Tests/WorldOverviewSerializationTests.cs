using System.Text.Json;
using Izotope.Core.Constants;
using Izotope.Server.Features.WorldOverview;

namespace Izotope.Core.Tests;

/// <summary>
/// Тесты корректной сериализации WorldOverviewResponse
/// (включая QuantumMass и EntityId в строковый JSON).
/// </summary>
public sealed class WorldOverviewSerializationTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    [Fact]
    public void Empty_response_serializes_with_isWorldGenerated_false()
    {
        var response = new WorldOverviewResponse();

        var json = JsonSerializer.Serialize(response, JsonOptions);

        Assert.Contains("\"isWorldGenerated\":false", json);
        Assert.Contains("\"entityTemplateCounts\":[]", json);
        Assert.Contains("\"substanceLocations\":[]", json);
    }

    [Fact]
    public void Response_with_ship_serializes_entityId_as_string()
    {
        var response = new WorldOverviewResponse
        {
            IsWorldGenerated = true,
            PlayerShip = new PlayerShipCoordinatesDto
            {
                EntityId = new EntityId(42),
                X = 100500,
                Y = -777
            }
        };

        var json = JsonSerializer.Serialize(response, JsonOptions);

        Assert.Contains("\"isWorldGenerated\":true", json);
        Assert.Contains("\"entityId\":\"42\"", json);
        Assert.Contains("\"x\":100500", json);
        Assert.Contains("\"y\":-777", json);
    }

    [Fact]
    public void Response_with_substance_serializes_amount_as_string()
    {
        var response = new WorldOverviewResponse
        {
            IsWorldGenerated = true,
            SubstanceLocations =
            [
                new SubstanceLocationDto
                {
                    EntityName = "Asteroid-1",
                    X = 10,
                    Y = 20,
                    SubstanceName = "Anchor",
                    Amount = new QuantumMass(999_000_000_000_000_000)
                }
            ]
        };

        var json = JsonSerializer.Serialize(response, JsonOptions);

        Assert.Contains("\"entityName\":\"Asteroid-1\"", json);
        Assert.Contains("\"x\":10", json);
        Assert.Contains("\"y\":20", json);
        Assert.Contains("\"substanceName\":\"Anchor\"", json);
        // QuantumMass должен сериализоваться как строка
        Assert.Contains("\"amount\":\"999000000000000000\"", json);
    }

    [Fact]
    public void Response_with_max_values_serializes_as_strings()
    {
        var response = new WorldOverviewResponse
        {
            IsWorldGenerated = true,
            PlayerShip = new PlayerShipCoordinatesDto
            {
                EntityId = new EntityId(ulong.MaxValue),
                X = long.MaxValue,
                Y = long.MinValue
            },
            SubstanceLocations =
            [
                new SubstanceLocationDto
                {
                    EntityName = "MaxEntity",
                    X = 0,
                    Y = 0,
                    SubstanceName = "Anomaly",
                    Amount = new QuantumMass(UInt128.MaxValue)
                }
            ]
        };

        var json = JsonSerializer.Serialize(response, JsonOptions);

        // EntityId как строка
        Assert.Contains($"\"entityId\":\"{ulong.MaxValue}\"", json);
        // QuantumMass как строка
        Assert.Contains($"\"amount\":\"{UInt128.MaxValue}\"", json);
        // Координаты как числа
        Assert.Contains($"\"x\":{long.MaxValue}", json);
        Assert.Contains($"\"y\":{long.MinValue}", json);
    }

    [Fact]
    public void EntityTemplateCount_serializes_correctly()
    {
        var dto = new EntityTemplateCountDto
        {
            TemplateName = "Star",
            Count = 5
        };

        var json = JsonSerializer.Serialize(dto, JsonOptions);

        Assert.Contains("\"templateName\":\"Star\"", json);
        Assert.Contains("\"count\":5", json);
    }

    [Fact]
    public void Full_response_round_trip()
    {
        var original = new WorldOverviewResponse
        {
            IsWorldGenerated = true,
            PlayerShip = new PlayerShipCoordinatesDto
            {
                EntityId = new EntityId(777),
                X = 123,
                Y = 456
            },
            EntityTemplateCounts =
            [
                new EntityTemplateCountDto { TemplateName = "Star", Count = 3 },
                new EntityTemplateCountDto { TemplateName = "Planet", Count = 7 }
            ],
            SubstanceLocations =
            [
                new SubstanceLocationDto
                {
                    EntityName = "Star-1",
                    X = 500,
                    Y = 100,
                    SubstanceName = "Impulse",
                    Amount = new QuantumMass(1_000_000)
                }
            ]
        };

        var json = JsonSerializer.Serialize(original, JsonOptions);
        var deserialized = JsonSerializer.Deserialize<WorldOverviewResponse>(json, JsonOptions);

        Assert.NotNull(deserialized);
        Assert.Equal(original.IsWorldGenerated, deserialized.IsWorldGenerated);
        Assert.NotNull(deserialized.PlayerShip);
        Assert.Equal(original.PlayerShip.EntityId, deserialized.PlayerShip.EntityId);
        Assert.Equal(original.PlayerShip.X, deserialized.PlayerShip.X);
        Assert.Equal(original.PlayerShip.Y, deserialized.PlayerShip.Y);
        Assert.Equal(original.EntityTemplateCounts.Count, deserialized.EntityTemplateCounts.Count);
        Assert.Equal(original.SubstanceLocations.Count, deserialized.SubstanceLocations.Count);
    }
}