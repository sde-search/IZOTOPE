using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Storage;
using Izotope.Server.Models;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Http;

namespace Izotope.Server.Tests;

public class OwnedEntityRulesTests
{
    private static readonly AuthenticatedPlayer Player = new()
    {
        PlayerId = 1001,
        ShipEntityId = 10,
        DisplayName = "Пилот",
    };

    [Fact]
    public void Parse_and_access_follow_ownership_rules()
    {
        Assert.True(OwnedEntityRules.TryParseEntityId("501", out var id));
        Assert.Equal(501, id);
        Assert.False(OwnedEntityRules.TryParseEntityId("0", out _));
        Assert.False(OwnedEntityRules.TryParseEntityId("abc", out _));

        Assert.Null(OwnedEntityRules.CheckAccess(Entity(10, null), 10, Player));
        Assert.Null(OwnedEntityRules.CheckAccess(Entity(501, 1001), 501, Player));
        Assert.Equal(404, Assert.IsAssignableFrom<IStatusCodeHttpResult>(
            OwnedEntityRules.CheckAccess(null, 501, Player)).StatusCode);
        Assert.Equal(403, Assert.IsAssignableFrom<IStatusCodeHttpResult>(
            OwnedEntityRules.CheckAccess(Entity(501, 1002), 501, Player)).StatusCode);
    }

    [Fact]
    public void Speed_property_is_detected_by_mechanic_registry()
    {
        var speed = new GameProperty
        {
            Id = "p_speed",
            Title = "Скорость",
            Reader = "speed",
            Substances = [new LedgerId(101)],
        };
        var other = new GameProperty
        {
            Id = "p_cargo",
            Title = "Трюм",
            Reader = "cargo",
            Substances = [new LedgerId(101)],
        };

        Assert.True(OwnedEntityRules.HasSpeedProperty([speed], mechanics: null));
        Assert.False(OwnedEntityRules.HasSpeedProperty([other], mechanics: null));

        var registry = new MechanicRegistry([new Izotope.Server.Features.Properties.Mechanics.SpeedMechanic()]);
        Assert.True(OwnedEntityRules.HasSpeedProperty([speed], registry));
        Assert.False(OwnedEntityRules.HasSpeedProperty([other], registry));
    }

    private static WorldEntityRecord Entity(long id, long? controller) => new()
    {
        Id = id,
        TemplateName = EntityTemplates.Base,
        ControllerPlayerId = controller,
    };
}
