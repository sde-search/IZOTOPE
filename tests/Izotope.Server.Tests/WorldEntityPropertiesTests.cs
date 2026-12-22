using Izotope.Core.Constants;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Tests;

public class WorldEntityPropertiesTests
{
    [Fact]
    public void Properties_round_trip_through_repository_json()
    {
        var properties = new[] { "prop_growth", "prop_speed" };

        var json = WorldRepository.SerializeProperties(properties);

        Assert.Equal("[\"prop_growth\",\"prop_speed\"]", json);
        Assert.Equal(properties, WorldRepository.ReadProperties(json));
        Assert.Empty(WorldRepository.ReadProperties("[]"));
    }

    [Fact]
    public void Map_point_carries_blueprint_and_category_kind()
    {
        var point = new WorldMapPoint(1, EntityTemplates.MapKindStar, "S", 10, 20, "bp_lab_test");

        Assert.Equal("bp_lab_test", point.BlueprintId);
        Assert.Equal(EntityTemplates.MapKindRockyPlanet, EntityTemplates.GetMapKind(EntityTemplates.Planet));
        Assert.Equal(EntityTemplates.MapKindPlayerShip, EntityTemplates.GetMapKind(EntityTemplates.Ship));
        Assert.Equal(EntityTemplates.MapKindBuiltObject, EntityTemplates.GetMapKind(EntityTemplates.PlayerShip));
        Assert.Equal(EntityTemplates.MapKindBuiltObject, EntityTemplates.GetMapKind(EntityTemplates.Base));
        Assert.Equal(EntityTemplates.MapKindBuiltObject, EntityTemplates.GetMapKind(EntityTemplates.ShipModule));
        Assert.Equal(EntityTemplates.PlayerShip, EntityTemplates.FromMapKind(EntityTemplates.MapKindBuiltObject));
    }

    [Fact]
    public void Record_defaults_are_legacy_null_and_empty()
    {
        var record = new WorldEntityRecord();

        Assert.Null(record.BlueprintId);
        Assert.Empty(record.Properties);
    }
}
