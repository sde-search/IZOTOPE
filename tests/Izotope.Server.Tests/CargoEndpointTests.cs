using Izotope.Core.Storage;
using Izotope.Server.Features.Cargo;
using Izotope.Server.Models;
using Microsoft.AspNetCore.Http;

namespace Izotope.Server.Tests;

public class CargoEndpointTests
{
    private static readonly AuthenticatedPlayer Player = new()
    {
        PlayerId = 1001,
        ShipEntityId = 10,
        DisplayName = "Пилот",
    };

    [Theory]
    [InlineData("20", 20)]
    [InlineData(" 42 ", 42)]
    [InlineData("9223372036854775807", long.MaxValue)]
    public void TryResolveEntityId_accepts_valid_ids(string raw, long expected)
    {
        Assert.True(CargoEndpoint.TryResolveEntityId(raw, out var id));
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
    public void TryResolveEntityId_rejects_invalid_ids(string? raw)
    {
        Assert.False(CargoEndpoint.TryResolveEntityId(raw, out var id));
        Assert.Equal(0, id);
    }

    [Fact]
    public void CheckEntityAccess_allows_ship_and_owned_entity()
    {
        Assert.Null(CargoEndpoint.CheckEntityAccess(10, Player, Entity(10, controller: 1002)));
        Assert.Null(CargoEndpoint.CheckEntityAccess(20, Player, Entity(20, controller: 1001)));
    }

    [Fact]
    public void CheckEntityAccess_rejects_missing_and_foreign_entities()
    {
        var missing = CargoEndpoint.CheckEntityAccess(20, Player, null);
        Assert.Equal(404, Assert.IsAssignableFrom<IStatusCodeHttpResult>(missing!).StatusCode);

        var foreign = CargoEndpoint.CheckEntityAccess(20, Player, Entity(20, controller: 1002));
        Assert.Equal(403, Assert.IsAssignableFrom<IStatusCodeHttpResult>(foreign!).StatusCode);

        var neutral = CargoEndpoint.CheckEntityAccess(20, Player, Entity(20, controller: null));
        Assert.Equal(403, Assert.IsAssignableFrom<IStatusCodeHttpResult>(neutral!).StatusCode);
    }

    private static WorldEntityRecord Entity(long id, long? controller) => new()
    {
        Id = id,
        TemplateName = "Base",
        ControllerPlayerId = controller,
    };
}
