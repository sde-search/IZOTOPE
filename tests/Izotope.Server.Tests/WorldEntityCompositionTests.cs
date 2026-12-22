using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Glyphs;
using Izotope.Server.Features.WorldOverview;
using Microsoft.AspNetCore.Http;

namespace Izotope.Server.Tests;

public class WorldEntityCompositionTests
{
    private static readonly GlyphCodec Codec = new("test-glyph-secret");

    [Fact]
    public void Planet_card_lists_slots_and_sums_their_mass()
    {
        var node = new SlotNode
        {
            BlueprintId = "bp_lab_planet",
            Materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal)
            {
                ["n1"] = new(SubstanceLedgers.Protium, new UInt128(0, 4_250)),
                ["n2"] = new(new LedgerId(206), new UInt128(0, 750)),
            },
        };
        var entity = new WorldEntityRecord
        {
            Id = 33_761,
            TemplateName = EntityTemplates.Planet,
            DisplayName = "Stuzet 7",
            X = 100_400,
            Y = 128_590,
            SlotsJson = BlueprintSerializer.Serialize(node),
            BlueprintId = "bp_lab_planet",
            ParentEntityId = 33_721,
            Properties = ["prop_speed"],
        };

        var dto = WorldEntityCompositionMath.Describe(entity, Codec);

        Assert.Equal(new EntityId(33_761), dto.Id);
        Assert.Equal(new EntityId(33_721), dto.ParentEntityId);
        Assert.Equal("Stuzet 7", dto.Name);
        Assert.Equal(EntityTemplates.Planet, dto.TemplateName);
        Assert.Equal("bp_lab_planet", dto.BlueprintId);
        Assert.Equal(Codec.EncodeStable(100_400, 128_590), dto.Glyph);
        Assert.Equal(new UInt128(0, 5_000), dto.TotalMass.Value);
        Assert.Equal(["prop_speed"], dto.Properties);

        Assert.Equal(2, dto.Composition.Count);
        Assert.Equal("101", dto.Composition[0].LedgerId);
        Assert.Equal(SubstanceNames.GetName(SubstanceLedgers.Protium), dto.Composition[0].Name);
        Assert.Equal(new UInt128(0, 4_250), dto.Composition[0].Amount.Value);
        Assert.Equal("206", dto.Composition[1].LedgerId);
        Assert.Equal(SubstanceNames.GetName(new LedgerId(206)), dto.Composition[1].Name);
    }

    [Fact]
    public void Empty_slots_give_empty_composition_and_zero_mass()
    {
        var entity = new WorldEntityRecord
        {
            Id = 5,
            TemplateName = EntityTemplates.Star,
            DisplayName = "Пустая звезда",
            SlotsJson = "{}",
        };

        var dto = WorldEntityCompositionMath.Describe(entity, Codec);

        Assert.Empty(dto.Composition);
        Assert.Equal(UInt128.Zero, dto.TotalMass.Value);
        Assert.Equal(new EntityId(5), dto.Id);
    }

    [Fact]
    public void Broken_slots_json_do_not_break_the_card()
    {
        var entity = new WorldEntityRecord
        {
            Id = 6,
            TemplateName = EntityTemplates.Planet,
            DisplayName = "Битые слоты",
            SlotsJson = "{oops",
        };

        var dto = WorldEntityCompositionMath.Describe(entity, Codec);

        Assert.Empty(dto.Composition);
        Assert.Equal(UInt128.Zero, dto.TotalMass.Value);
    }

    [Fact]
    public void Card_json_keeps_big_numbers_as_strings()
    {
        var node = new SlotNode
        {
            BlueprintId = "bp_lab_planet",
            Materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal)
            {
                ["n1"] = new(SubstanceLedgers.Protium, UInt128.Parse("425000000000000000")),
            },
        };
        var entity = new WorldEntityRecord
        {
            Id = 33_761,
            TemplateName = EntityTemplates.Planet,
            DisplayName = "Stuzet 7",
            SlotsJson = BlueprintSerializer.Serialize(node),
            BlueprintId = "bp_lab_planet",
            ParentEntityId = 33_721,
        };

        var json = JsonSerializer.Serialize(WorldEntityCompositionMath.Describe(entity, Codec));
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var line = root.GetProperty("composition")[0];

        Assert.Equal(JsonValueKind.String, root.GetProperty("id").ValueKind);
        Assert.Equal("33761", root.GetProperty("id").GetString());
        Assert.Equal(JsonValueKind.String, root.GetProperty("parentEntityId").ValueKind);
        Assert.Equal("33721", root.GetProperty("parentEntityId").GetString());
        Assert.Equal(JsonValueKind.String, root.GetProperty("totalMass").ValueKind);
        Assert.Equal("425000000000000000", root.GetProperty("totalMass").GetString());
        Assert.Equal(JsonValueKind.String, line.GetProperty("ledgerId").ValueKind);
        Assert.Equal(JsonValueKind.String, line.GetProperty("amount").ValueKind);
        Assert.Equal("425000000000000000", line.GetProperty("amount").GetString());
        Assert.False(string.IsNullOrWhiteSpace(line.GetProperty("name").GetString()));
        Assert.Equal("bp_lab_planet", root.GetProperty("blueprintId").GetString());
        Assert.Equal(Codec.EncodeStable(0, 0), root.GetProperty("glyph").GetString());
        Assert.False(root.TryGetProperty("x", out _), "сырая координата x не отдаётся");
        Assert.False(root.TryGetProperty("y", out _), "сырая координата y не отдаётся");
    }

    [Fact]
    public void Unknown_entity_is_404_and_known_entity_is_200()
    {
        var missing = WorldEntityEndpoint.DescribeOrNotFound(null, new EntityId(404), Codec);
        Assert.Equal(
            StatusCodes.Status404NotFound,
            Assert.IsAssignableFrom<IStatusCodeHttpResult>(missing).StatusCode);

        var entity = new WorldEntityRecord
        {
            Id = 7,
            TemplateName = EntityTemplates.Planet,
            DisplayName = "Планета",
            SlotsJson = "{}",
        };
        var found = WorldEntityEndpoint.DescribeOrNotFound(entity, new EntityId(7), Codec);
        Assert.True(
            found is not IStatusCodeHttpResult status || status.StatusCode == StatusCodes.Status200OK,
            "Найденная сущность не должна отдавать ошибку");
    }
}
