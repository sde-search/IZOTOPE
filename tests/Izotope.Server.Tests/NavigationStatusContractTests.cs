using System.Text.Json;
using Izotope.Core.Constants;
using Izotope.Server.Features.Navigation;

namespace Izotope.Server.Tests;

public class NavigationStatusContractTests
{
    [Fact]
    public void Status_exposes_actual_speed_unit_and_icon()
    {
        var response = new NavigationStatusResponse
        {
            ShipEntityId = new EntityId(33720),
            CurrentGlyph = "⟨current⟩",
            Speed = 5,
            MaxSpeed = 5,
            RemainingDistance = new QuantumMass(UInt128.Zero),
        };

        var json = JsonSerializer.Serialize(response, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        });

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal(5, root.GetProperty("maxSpeed").GetInt64());
        Assert.Equal("ед./ч", root.GetProperty("speedUnit").GetString());
        Assert.Equal("speed", root.GetProperty("speedIcon").GetString());
        Assert.Equal("⟨current⟩", root.GetProperty("currentGlyph").GetString());
    }

    [Fact]
    public void Status_without_admin_key_has_glyphs_and_no_raw_coordinates()
    {
        var response = new NavigationStatusResponse
        {
            ShipEntityId = new EntityId(33720),
            CurrentGlyph = "⟨current⟩",
            TargetGlyph = "⟨target⟩",
            IsInTransit = true,
            RemainingDistance = new QuantumMass(UInt128.Zero),
        };

        var json = JsonSerializer.Serialize(response, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        });

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal("⟨target⟩", root.GetProperty("targetGlyph").GetString());
        Assert.False(root.TryGetProperty("currentX", out _));
        Assert.False(root.TryGetProperty("currentY", out _));
        Assert.False(root.TryGetProperty("targetX", out _));
        Assert.False(root.TryGetProperty("targetY", out _));
    }

    [Fact]
    public void Admin_status_keeps_raw_coordinates()
    {
        var response = new NavigationStatusResponse
        {
            ShipEntityId = new EntityId(33720),
            CurrentGlyph = "⟨current⟩",
            TargetGlyph = "⟨target⟩",
            CurrentX = 10,
            CurrentY = 20,
            TargetX = 30,
            TargetY = 40,
            IsInTransit = true,
            RemainingDistance = new QuantumMass(UInt128.Zero),
        };

        var json = JsonSerializer.Serialize(response, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        });

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal(10, root.GetProperty("currentX").GetInt64());
        Assert.Equal(20, root.GetProperty("currentY").GetInt64());
        Assert.Equal(30, root.GetProperty("targetX").GetInt64());
        Assert.Equal(40, root.GetProperty("targetY").GetInt64());
    }
}
