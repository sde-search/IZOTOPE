using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;

namespace Izotope.Server.Services;

/// <summary>Собирает MechanicContext из записи мира и свойства.</summary>
public static class MechanicContextBuilder
{
    public static MechanicContext Build(WorldEntityRecord entity, GameProperty property)
    {
        var materials = ReadMaterials(entity.SlotsJson);
        return new MechanicContext
        {
            Cells = materials,
            TotalMass = Sum(materials),
            Properties = [property],
            Parameters = property.Parameters,
            Traits = MaterialTraitRegistry.Default,
            StateJson = ReadState(entity.State, property.Reader),
            Channel = ChannelOf(materials, property),
        };
    }

    public static string ReadState(string stateJson, string key)
    {
        try
        {
            using var document = JsonDocument.Parse(stateJson);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty(key, out var value))
                return value.GetRawText();
        }
        catch (JsonException)
        {
        }

        return "{}";
    }

    private static List<MaterialFill> ReadMaterials(string slotsJson)
    {
        var node = BlueprintSerializer.Deserialize(slotsJson);
        if (node == null)
            return [];
        return BlueprintValidator.FlattenTotalMaterials(node)
            .Select(pair => new MaterialFill(pair.Key, pair.Value))
            .ToList();
    }

    private static UInt128 Sum(IEnumerable<MaterialFill> materials)
    {
        UInt128 sum = UInt128.Zero;
        foreach (var material in materials)
            sum += material.Mass;
        return sum;
    }

    private static PropertyChannel ChannelOf(
        IReadOnlyList<MaterialFill> materials,
        GameProperty property)
    {
        if (property.Substances.Count == 0)
            return PropertyChannel.Empty;

        UInt128 useful = UInt128.Zero;
        UInt128 cells = UInt128.Zero;
        foreach (var material in materials)
        {
            var share = 0;
            foreach (var substance in property.Substances)
                share = Math.Max(share, SubstanceComposition.SharePermille(material.LedgerId, substance));
            if (!SubstanceComposition.PassesThreshold(share))
                continue;
            cells += material.Mass;
            useful += material.Mass * (UInt128)share / (UInt128)SubstanceComposition.ShareScale;
        }

        return cells == UInt128.Zero
            ? PropertyChannel.Empty
            : new PropertyChannel(useful, cells, (int)(useful * 1000 / cells));
    }
}
