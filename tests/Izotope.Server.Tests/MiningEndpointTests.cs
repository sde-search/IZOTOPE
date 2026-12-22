using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Features.Mechanics.Mining;
using Izotope.Server.Models;
using Microsoft.AspNetCore.Http;

namespace Izotope.Server.Tests;

public class MiningEndpointTests
{
    private static readonly AuthenticatedPlayer Player = new()
    {
        PlayerId = 1001,
        ShipEntityId = 10,
        DisplayName = "Пилот",
    };

    [Fact]
    public void TryResolveEntityId_uses_ship_or_valid_entity_id()
    {
        Assert.True(MiningEndpoints.TryResolveEntityId(null, 10, out var defaultId));
        Assert.Equal(10, defaultId);

        Assert.True(MiningEndpoints.TryResolveEntityId("  ", 10, out var blankId));
        Assert.Equal(10, blankId);

        Assert.True(MiningEndpoints.TryResolveEntityId("20", 10, out var explicitId));
        Assert.Equal(20, explicitId);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("abc")]
    [InlineData("9223372036854775808")]
    [InlineData("18446744073709551616")]
    public void TryResolveEntityId_rejects_invalid_ids(string raw)
    {
        Assert.False(MiningEndpoints.TryResolveEntityId(raw, 10, out var entityId));
        Assert.Equal(10, entityId);
    }

    [Fact]
    public void CheckEntityAccess_returns_404_for_missing_entity()
    {
        var result = MiningEndpoints.CheckEntityAccess(20, Player, null);

        Assert.NotNull(result);
        Assert.Equal(404, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
    }

    [Fact]
    public void CheckEntityAccess_returns_403_for_foreign_entity()
    {
        var foreign = new WorldEntityRecord
        {
            Id = 20,
            TemplateName = "Base",
            ControllerPlayerId = 1002,
        };

        var result = MiningEndpoints.CheckEntityAccess(20, Player, foreign);

        Assert.NotNull(result);
        Assert.Equal(403, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
    }

    [Fact]
    public void CheckEntityAccess_allows_ship_and_owned_entity()
    {
        var ship = new WorldEntityRecord { Id = 10, TemplateName = "PlayerShip" };
        var owned = new WorldEntityRecord
        {
            Id = 20,
            TemplateName = "Base",
            ControllerPlayerId = 1001,
        };

        Assert.Null(MiningEndpoints.CheckEntityAccess(10, Player, ship));
        Assert.Null(MiningEndpoints.CheckEntityAccess(20, Player, owned));
    }

    [Fact]
    public void TryGetPlayer_reflects_auth_item()
    {
        var anonymous = new DefaultHttpContext();
        Assert.False(MiningEndpoints.TryGetPlayer(anonymous, out _));

        var authenticated = new DefaultHttpContext();
        authenticated.Items["Player"] = Player;
        Assert.True(MiningEndpoints.TryGetPlayer(authenticated, out var player));
        Assert.Same(Player, player);
    }

    [Fact]
    public void HasRequiredServices_is_false_when_any_dependency_is_missing()
    {
        var world = new WorldRepository("Host=localhost");

        Assert.False(MiningEndpoints.HasRequiredServices(null, null, null));
        Assert.False(MiningEndpoints.HasRequiredServices(world, null, null));
    }
}
