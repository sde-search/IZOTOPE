using System.Text.Json;
using Izotope.Core.Constants;
using Izotope.Server.Features.Navigation;

namespace Izotope.Core.Tests;

public class NavigationStatusContractTests
{
    [Fact]
    public void Status_exposes_actual_speed_unit_and_icon()
    {
        var response = new NavigationStatusResponse
        {
            ShipEntityId = new EntityId(33720),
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
    }
}
