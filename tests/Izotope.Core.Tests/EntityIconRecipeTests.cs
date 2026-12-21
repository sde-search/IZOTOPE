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

    [Fact]
    public void Describe_matches_palette_formula_and_rings_rule()
    {
        var keys = new[] { "anchor", "flow", "bond", "boundary", "impulse", "decay", "signal", "anomaly" };
        foreach (var entityId in new long[] { 0, 17, 42, -17, 123456 })
        {
            var seed = (int)(entityId & 0x7FFFFFFF);
            var (pr, pg, pb) = Palette.GetColor(keys[Mod(seed, 8)]);
            var (ar, ag, ab) = Palette.GetColor(keys[Mod(seed / 8, 8)]);
            var star = EntityIconRecipe.Describe(EntityTemplates.MapKindStar, entityId);
            Assert.Equal($"#{pr:x2}{pg:x2}{pb:x2}", star.PrimaryHex);
            Assert.Equal($"#{ar:x2}{ag:x2}{ab:x2}", star.AccentHex);
            Assert.Equal("star", star.ShapeKind);
            Assert.False(star.HasRings);

            var gas = EntityIconRecipe.Describe(EntityTemplates.MapKindGasPlanet, entityId);
            Assert.Equal("gas", gas.ShapeKind);
            Assert.Equal(Mod(seed, 3) == 0, gas.HasRings);
            Assert.Equal(star.PrimaryHex, gas.PrimaryHex);
        }

        Assert.Equal("planet", EntityIconRecipe.Describe(EntityTemplates.MapKindRockyPlanet, 1).ShapeKind);
        Assert.Equal("triangle", EntityIconRecipe.Describe(EntityTemplates.MapKindBuiltObject, 1).ShapeKind);
        Assert.Equal("ship", EntityIconRecipe.Describe(EntityTemplates.MapKindPlayerShip, 1).ShapeKind);
        Assert.Equal("unknown", EntityIconRecipe.Describe(EntityTemplates.MapKindOther, 1).ShapeKind);
        Assert.True(EntityIconRecipe.Describe(EntityTemplates.MapKindGasPlanet, 42).HasRings);
        Assert.False(EntityIconRecipe.Describe(EntityTemplates.MapKindGasPlanet, 17).HasRings);
    }

    private static int Mod(int value, int modulo)
    {
        var result = value % modulo;
        return result < 0 ? result + modulo : result;
    }
}
