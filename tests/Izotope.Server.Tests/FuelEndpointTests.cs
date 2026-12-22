using Izotope.Core.Storage;
using Izotope.Server.Features.Fuel;
using Izotope.Server.Models;
using Microsoft.AspNetCore.Http;

namespace Izotope.Server.Tests;

public class FuelEndpointTests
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
        Assert.True(FuelEndpoint.TryResolveEntityId(raw, out var id));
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
        Assert.False(FuelEndpoint.TryResolveEntityId(raw, out var id));
        Assert.Equal(0, id);
    }

    [Fact]
    public void TankDiagnostics_reports_raw_balance_installed_cell_and_free_reserve()
    {
        var resolved = FuelEndpoint.TankDiagnostics(
            balanceProtium: new UInt128(0, 15628),
            installedProtium: new UInt128(0, 40650),
            fill: new UInt128(0, 15628));
        Assert.Equal(new UInt128(0, 15628), resolved.BalanceProtium);
        Assert.Equal(new UInt128(0, 40650), resolved.InstalledCell101);
        Assert.Equal(UInt128.Zero, resolved.FreeTankReserve);

        var free = FuelEndpoint.TankDiagnostics(
            balanceProtium: new UInt128(0, 30000),
            installedProtium: new UInt128(0, 10000),
            fill: new UInt128(0, 30000));
        Assert.Equal(new UInt128(0, 20000), free.FreeTankReserve);
    }

    [Fact]
    public void CheckEntityAccess_allows_ship_and_owned_entity()
    {
        Assert.Null(FuelEndpoint.CheckEntityAccess(10, Player, Entity(10, controller: 1002)));
        Assert.Null(FuelEndpoint.CheckEntityAccess(20, Player, Entity(20, controller: 1001)));
    }

    [Fact]
    public void CheckEntityAccess_rejects_missing_and_foreign_entities()
    {
        var missing = FuelEndpoint.CheckEntityAccess(20, Player, null);
        Assert.Equal(404, Assert.IsAssignableFrom<IStatusCodeHttpResult>(missing!).StatusCode);

        var foreign = FuelEndpoint.CheckEntityAccess(20, Player, Entity(20, controller: 1002));
        Assert.Equal(403, Assert.IsAssignableFrom<IStatusCodeHttpResult>(foreign!).StatusCode);

        var neutral = FuelEndpoint.CheckEntityAccess(20, Player, Entity(20, controller: null));
        Assert.Equal(403, Assert.IsAssignableFrom<IStatusCodeHttpResult>(neutral!).StatusCode);
    }

    private static WorldEntityRecord Entity(long id, long? controller) => new()
    {
        Id = id,
        TemplateName = "Base",
        ControllerPlayerId = controller,
    };
}
