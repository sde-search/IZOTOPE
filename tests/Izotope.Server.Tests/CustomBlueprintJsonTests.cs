using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Infrastructure.Blueprints;

namespace Izotope.Server.Tests;

public class CustomBlueprintJsonTests
{
    [Fact]
    public void Mass_is_written_as_a_string()
    {
        var graph = new BlueprintGraph
        {
            Name = "Скорость",
            Nodes =
            [
                new()
                {
                    Id = 1,
                    Label = "Протий",
                    LedgerId = SubstanceLedgers.Protium.Value,
                    Mass = new UInt128(0, 2_500_000),
                },
            ],
        };

        var json = CustomBlueprintJson.Serialize(graph);

        Assert.Contains("\"mass\":\"2500000\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"links\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Old_graph_without_mass_reads_as_zero_and_ignores_links()
    {
        const string old =
            """
            {
              "links": [{"fromNode":1,"fromCorner":"br","toNode":2,"toCorner":"tl"}],
              "nodes": [
                {"id":1,"label":"Рама","ledgerId":201,"x":0,"y":0},
                {"id":2,"label":"Обшивка","ledgerId":213,"x":160,"y":0}
              ]
            }
            """;

        var graph = CustomBlueprintJson.Deserialize("Старый", old);

        Assert.NotNull(graph);
        Assert.Equal(2, graph!.Nodes.Count);
        Assert.All(graph.Nodes, node => Assert.Equal(UInt128.Zero, node.Mass));
        Assert.Empty(graph.Links);
        Assert.Empty(graph.Roles);
    }

    [Fact]
    public void Roles_round_trip_and_empty_roles_stay_empty()
    {
        var graph = new BlueprintGraph
        {
            Name = "Корабль",
            Nodes = [new() { Id = 1, Label = "Корпус", LedgerId = 214, Mass = 1 }],
            Roles = ["player_start", "builder"],
        };

        var json = CustomBlueprintJson.Serialize(graph);
        var restored = CustomBlueprintJson.Deserialize("Корабль", json);

        Assert.NotNull(restored);
        Assert.Equal(["player_start", "builder"], restored!.Roles);

        var noRoles = CustomBlueprintJson.Deserialize(
            "Без ролей", """{"nodes":[{"id":1,"label":"Корпус","ledgerId":214,"mass":"1"}]}""");
        Assert.NotNull(noRoles);
        Assert.Empty(noRoles!.Roles);
    }

    [Fact]
    public void Mass_as_a_number_is_still_read()
    {
        const string legacy =
            """
            {"nodes":[{"id":1,"label":"Рама","ledgerId":201,"mass":1500}]}
            """;

        var graph = CustomBlueprintJson.Deserialize("Старый", legacy);

        Assert.NotNull(graph);
        Assert.Equal(new UInt128(0, 1500), Assert.Single(graph!.Nodes).Mass);
    }
}
