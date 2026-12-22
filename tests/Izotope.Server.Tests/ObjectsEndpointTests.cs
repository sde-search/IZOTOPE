using Izotope.Server.Features.Mechanics.Objects;
using Izotope.Server.Models;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Microsoft.AspNetCore.Http;

namespace Izotope.Server.Tests;

public class ObjectsEndpointTests
{
    private static readonly GlyphCodec Codec = new("test-glyph-secret");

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

        var objects = ObjectsEndpoint.Describe(entities, Player.PlayerId, Player.ShipEntityId, catalog, Codec);

        Assert.Equal(2, objects.Count);
        var ship = objects[0];
        Assert.Equal("10", ship.Id);
        Assert.Equal(EntityTemplates.PlayerShip, ship.Name);
        Assert.Equal("bp_ship", ship.BlueprintId);
        Assert.Equal(Codec.EncodeStable(100, 200), ship.Glyph);
        Assert.True(ship.IsShip);
        Assert.False(ship.HasAi);
        Assert.False(ship.HasMining);
        Assert.True(ship.HasCargo);
        Assert.True(ship.HasSpeed);
        Assert.False(ship.InTransit);
        Assert.Equal("idle", ship.CourseMode);
        Assert.Equal(["cargo", "speed"], ship.Mechanics);

        var station = objects[1];
        Assert.Equal("20", station.Id);
        Assert.Equal("Буровой автомат", station.Name);
        Assert.Equal("Буровой автомат", station.DisplayName);
        Assert.Equal(EntityTemplates.Base, station.TemplateName);
        Assert.Null(station.BlueprintId);
        Assert.Equal(Codec.EncodeStable(110, 210), station.Glyph);
        Assert.False(station.IsShip);
        Assert.True(station.HasAi);
        Assert.True(station.HasMining);
        Assert.True(station.HasCargo);
        Assert.False(station.HasSpeed);
        Assert.Equal(["ai", "mining.t1", "cargo"], station.Mechanics);
    }

    [Fact]
    public void OwnedObject_json_has_glyph_and_no_raw_coordinates()
    {
        Assert.Null(typeof(OwnedObjectDto).GetProperty("X"));
        Assert.Null(typeof(OwnedObjectDto).GetProperty("Y"));

        var dto = new OwnedObjectDto { Id = "10", Glyph = "g" };
        var json = System.Text.Json.JsonSerializer.Serialize(
            dto,
            new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase });
        Assert.Contains("\"glyph\":\"g\"", json);
        Assert.Contains("\"inTransit\":false", json);
        Assert.Contains("\"courseMode\":\"idle\"", json);
        Assert.DoesNotContain("\"x\":", json);
        Assert.DoesNotContain("\"y\":", json);
    }

    [Fact]
    public void Describe_maps_in_transit_and_course_mode_for_each_object()
    {
        var catalog = new Dictionary<string, GameProperty>(StringComparer.Ordinal);
        var entities = new[]
        {
            new WorldEntityRecord
            {
                Id = 10,
                TemplateName = EntityTemplates.PlayerShip,
                DisplayName = "Флагман",
                X = 0, Y = 0,
            },
            new WorldEntityRecord
            {
                Id = 20,
                TemplateName = EntityTemplates.Base,
                DisplayName = "Буровой",
                X = 50, Y = 0,
                ControllerPlayerId = 1001,
            },
        };
        var modes = new Dictionary<long, string> { [10] = "target", [20] = "heading" };

        var objects = ObjectsEndpoint.Describe(
            entities, Player.PlayerId, Player.ShipEntityId, catalog, Codec, null, modes);

        Assert.Equal(2, objects.Count);
        Assert.True(objects[0].InTransit);
        Assert.Equal("target", objects[0].CourseMode);
        Assert.True(objects[1].InTransit);
        Assert.Equal("heading", objects[1].CourseMode);
    }

    [Fact]
    public async Task Objects_endpoint_batch_loads_navigation_modes_and_marks_idle()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        await world.BulkInsertAsync(
        [
            new WorldEntityRecord
            {
                Id = 10,
                TemplateName = EntityTemplates.PlayerShip,
                DisplayName = "Флагман",
                ControllerPlayerId = 1001,
            },
            new WorldEntityRecord
            {
                Id = 20,
                TemplateName = EntityTemplates.Base,
                DisplayName = "Стоянка",
                ControllerPlayerId = 1001,
            },
        ]);
        var nav = new NavigationRepository(test.ConnectionString);
        await nav.SetCourseAsync(10, 500, 0, 7, CancellationToken.None);

        var entities = await world.GetOwnedEntitiesAsync(1001, 10, CancellationToken.None);
        var modes = await nav.GetCourseModesAsync(entities.Select(e => e.Id).ToArray(), CancellationToken.None);
        var objects = ObjectsEndpoint.Describe(
            entities, 1001, 10, new Dictionary<string, GameProperty>(StringComparer.Ordinal), Codec, null, modes);

        var flying = objects.Single(o => o.Id == "10");
        var idle = objects.Single(o => o.Id == "20");
        Assert.True(flying.InTransit);
        Assert.Equal("target", flying.CourseMode);
        Assert.False(idle.InTransit);
        Assert.Equal("idle", idle.CourseMode);
    }

    private static GameProperty Prop(string id, string reader) => new()
    {
        Id = id,
        Title = id,
        Reader = reader,
        Substances = [new LedgerId(315)],
    };
}
