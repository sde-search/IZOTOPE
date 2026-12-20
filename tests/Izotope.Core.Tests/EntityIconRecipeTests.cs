using Izotope.Core.Constants;
using Izotope.Core.Icons;

namespace Izotope.Core.Tests;

public class EntityIconRecipeTests
{
    [Fact]
    public void Same_entity_renders_the_same_icon()
    {
        var a = PngEncoder.Encode(EntityIconRecipe.Render(EntityTemplates.MapKindStar, 17));
        var b = PngEncoder.Encode(EntityIconRecipe.Render(EntityTemplates.MapKindStar, 17));
        Assert.Equal(a, b);
    }

    [Fact]
    public void Star_and_planet_of_the_same_id_differ()
    {
        var star = PngEncoder.Encode(EntityIconRecipe.Render(EntityTemplates.MapKindStar, 17));
        var planet = PngEncoder.Encode(EntityIconRecipe.Render(EntityTemplates.MapKindRockyPlanet, 17));
        Assert.NotEqual(star, planet);
    }

    [Fact]
    public void Built_object_icon_is_deterministic_and_differs_from_ship_and_star()
    {
        var builtA = PngEncoder.Encode(EntityIconRecipe.Render(EntityTemplates.MapKindBuiltObject, 17));
        var builtB = PngEncoder.Encode(EntityIconRecipe.Render(EntityTemplates.MapKindBuiltObject, 17));
        var ship = PngEncoder.Encode(EntityIconRecipe.Render(EntityTemplates.MapKindPlayerShip, 17));
        var star = PngEncoder.Encode(EntityIconRecipe.Render(EntityTemplates.MapKindStar, 17));

        Assert.Equal(builtA, builtB);
        Assert.NotEqual(builtA, ship);
        Assert.NotEqual(builtA, star);
    }
}
