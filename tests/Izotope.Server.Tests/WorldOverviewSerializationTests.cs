using System.Text.Json;
using Izotope.Core.Constants;
using Izotope.Server.Features.WorldOverview;

namespace Izotope.Server.Tests;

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
                Glyph = "g-ship"
            }
        };

        var json = JsonSerializer.Serialize(response, JsonOptions);

        Assert.Contains("\"isWorldGenerated\":true", json);
        Assert.Contains("\"entityId\":\"42\"", json);
        Assert.Contains("\"glyph\":\"g-ship\"", json);
        Assert.DoesNotContain("\"x\":", json);
        Assert.DoesNotContain("\"y\":", json);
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
                    Glyph = "g-rock",
                    SubstanceName = "Anchor",
                    Amount = new QuantumMass(999_000_000_000_000_000)
                }
            ]
        };

        var json = JsonSerializer.Serialize(response, JsonOptions);

        Assert.Contains("\"entityName\":\"Asteroid-1\"", json);
        Assert.Contains("\"glyph\":\"g-rock\"", json);
        Assert.Contains("\"substanceName\":\"Anchor\"", json);
        Assert.DoesNotContain("\"x\":", json);
        Assert.DoesNotContain("\"y\":", json);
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
                Glyph = "g-max"
            },
            SubstanceLocations =
            [
                new SubstanceLocationDto
                {
                    EntityName = "MaxEntity",
                    Glyph = "g-zero",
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
        // Вместо сырых координат — только глиф
        Assert.Contains("\"glyph\":\"g-max\"", json);
        Assert.Contains("\"glyph\":\"g-zero\"", json);
        Assert.DoesNotContain("\"x\":", json);
        Assert.DoesNotContain("\"y\":", json);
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
                Glyph = "g-777"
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
                    Glyph = "g-star",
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
        Assert.Equal(original.PlayerShip.Glyph, deserialized.PlayerShip.Glyph);
        Assert.Equal(original.EntityTemplateCounts.Count, deserialized.EntityTemplateCounts.Count);
        Assert.Equal(original.SubstanceLocations.Count, deserialized.SubstanceLocations.Count);
    }

    [Fact]
    public void ConservationSummary_serializes_correctly()
    {
        var summary = new ConservationSummaryDto
        {
            TotalEmitted = new QuantumMass(UInt128.Parse("100000000000000000000000000000000")),
            AllocatedToEntities = new QuantumMass(UInt128.Parse("5000000000000000000")),
            RemainingFreeSpace = new QuantumMass(UInt128.Parse("99995000000000000000000000000000")),
            AllocatedByTemplate =
            [
                new AccountAllocationDto
                {
                    TemplateName = "Star",
                    EntityCount = 42,
                    AllocatedMass = new QuantumMass(4_000_000_000_000_000_000),
                },
                new AccountAllocationDto
                {
                    TemplateName = "RockyPlanet",
                    EntityCount = 100,
                    AllocatedMass = new QuantumMass(1_000_000_000_000_000_000),
                },
            ],
            IsBalanced = true,
        };

        var json = JsonSerializer.Serialize(summary, JsonOptions);
        var deserialized = JsonSerializer.Deserialize<ConservationSummaryDto>(json, JsonOptions);

        Assert.NotNull(deserialized);
        Assert.Equal(summary.TotalEmitted, deserialized.TotalEmitted);
        Assert.Equal(summary.AllocatedToEntities, deserialized.AllocatedToEntities);
        Assert.Equal(summary.RemainingFreeSpace, deserialized.RemainingFreeSpace);
        Assert.Equal(summary.IsBalanced, deserialized.IsBalanced);
        Assert.Equal(summary.AllocatedByTemplate.Count, deserialized.AllocatedByTemplate.Count);
        Assert.Contains("\"totalEmitted\"", json);
        Assert.Contains("\"isBalanced\":true", json);
    }

    [Fact]
    public void Full_response_with_conservation_serializes()
    {
        var response = new WorldOverviewResponse
        {
            IsWorldGenerated = true,
            ConservationSummary = new ConservationSummaryDto
            {
                TotalEmitted = new QuantumMass(1_000_000),
                AllocatedToEntities = new QuantumMass(600_000),
                RemainingFreeSpace = new QuantumMass(400_000),
                AllocatedByTemplate =
                [
                    new AccountAllocationDto
                    {
                        TemplateName = "Star",
                        EntityCount = 1,
                        AllocatedMass = new QuantumMass(600_000),
                    },
                ],
                IsBalanced = true,
            },
        };

        var json = JsonSerializer.Serialize(response, JsonOptions);
        var deserialized = JsonSerializer.Deserialize<WorldOverviewResponse>(json, JsonOptions);

        Assert.NotNull(deserialized);
        Assert.NotNull(deserialized.ConservationSummary);
        Assert.Equal(response.ConservationSummary.IsBalanced, deserialized.ConservationSummary.IsBalanced);
        Assert.Contains("\"conservationSummary\"", json);
    }
}