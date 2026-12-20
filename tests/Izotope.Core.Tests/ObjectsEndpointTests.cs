using Izotope.Server.Features.Mechanics.Objects;
using Izotope.Server.Models;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Storage;
using Microsoft.AspNetCore.Http;

namespace Izotope.Core.Tests;

public class ObjectsEndpointTests
{
    private static readonly AuthenticatedPlayer Player = new()
    {
        PlayerId = 1001,
        ShipEntityId = 10,
        DisplayName = "Пилот",
    };

    [Fact]
    public void TryGetPlayer_requires_auth_item()
    {
        Assert.False(ObjectsEndpoint.TryGetPlayer(new DefaultHttpContext(), out _));

        var context = new DefaultHttpContext();
        context.Items["Player"] = Player;
        Assert.True(ObjectsEndpoint.TryGetPlayer(context, out var player));
        Assert.Same(Player, player);
    }

    [Fact]
    public void Required_services_and_503_error()
    {
        Assert.False(ObjectsEndpoint.HasRequiredServices(null, null));
        var missing = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
        Assert.False(ObjectsEndpoint.HasRequiredServices(
            null, new Izotope.Server.Services.PropertyFileStore(missing)));
        Assert.Equal(503, Assert.IsAssignableFrom<IStatusCodeHttpResult>(
            ObjectsEndpoint.ServicesUnavailable()).StatusCode);
    }

    [Fact]
    public void Describe_returns_only_ship_and_owned_entities_with_mechanics_flags()
    {
        var catalog = new Dictionary<string, GameProperty>(StringComparer.Ordinal)
        {
            ["p_ai"] = Prop("p_ai", " AI "),
            ["p_cargo"] = Prop("p_cargo", "cargo"),
            ["p_m1"] = Prop("p_m1", "mining.t1"),
            ["p_m1_dup"] = Prop("p_m1_dup", "mining.t1"),
            ["p_speed"] = Prop("p_speed", "speed"),
            ["p_empty"] = Prop("p_empty", ""),
        };
        var entities = new[]
        {
            new WorldEntityRecord
            {
                Id = 10,
                TemplateName = EntityTemplates.PlayerShip,
                DisplayName = "",
                BlueprintId = "bp_ship",
                X = 100,
                Y = 200,
                Properties = ["p_cargo", "p_speed", "p_empty", "missing"],
                ControllerPlayerId = null,
            },
            new WorldEntityRecord
            {
                Id = 20,
                TemplateName = EntityTemplates.Base,
                DisplayName = "Буровой автомат",
                X = 110,
                Y = 210,
                Properties = ["p_ai", "p_m1", "p_m1_dup", "p_cargo"],
                ControllerPlayerId = 1001,
            },
            new WorldEntityRecord
            {
                Id = 30,
                TemplateName = EntityTemplates.Base,
                DisplayName = "Чужой",
                ControllerPlayerId = 1002,
            },
            new WorldEntityRecord
            {
                Id = 40,
                TemplateName = EntityTemplates.RockyPlanet,
                DisplayName = "Нейтральная планета",
                ControllerPlayerId = null,
            },
        };

        var objects = ObjectsEndpoint.Describe(entities, Player.PlayerId, Player.ShipEntityId, catalog);

        Assert.Equal(2, objects.Count);
        var ship = objects[0];
        Assert.Equal("10", ship.Id);
        Assert.Equal(EntityTemplates.PlayerShip, ship.Name);
        Assert.Equal("bp_ship", ship.BlueprintId);
        Assert.Equal(100, ship.X);
        Assert.Equal(200, ship.Y);
        Assert.True(ship.IsShip);
        Assert.False(ship.HasAi);
        Assert.False(ship.HasMining);
        Assert.True(ship.HasCargo);
        Assert.Equal(["cargo", "speed"], ship.Mechanics);

        var station = objects[1];
        Assert.Equal("20", station.Id);
        Assert.Equal("Буровой автомат", station.Name);
        Assert.Equal("Буровой автомат", station.DisplayName);
        Assert.Equal(EntityTemplates.Base, station.TemplateName);
        Assert.Null(station.BlueprintId);
        Assert.False(station.IsShip);
        Assert.True(station.HasAi);
        Assert.True(station.HasMining);
        Assert.True(station.HasCargo);
        Assert.Equal(["ai", "mining.t1", "cargo"], station.Mechanics);
    }

    private static GameProperty Prop(string id, string reader) => new()
    {
        Id = id,
        Title = id,
        Reader = reader,
        Substances = [new LedgerId(315)],
    };
}
