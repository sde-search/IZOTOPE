using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;

namespace Izotope.Infrastructure.Blueprints;

/// <summary>
/// Компактный JSON-сериализатор дерева слотов (SlotNode) для world_entities.slots (JSONB).
/// Все значения UInt128 (массы) сериализуются строго как строки.
/// </summary>
public static class BlueprintSerializer
{
    public static string Serialize(SlotNode root)
    {
        ArgumentNullException.ThrowIfNull(root);

        var buffer = new ArrayBufferWriter<byte>(512);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            WriteNode(writer, root);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    public static SlotNode? Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            return null;

        if (!root.TryGetProperty("blueprintId", out var bpProp) || bpProp.ValueKind != JsonValueKind.String)
            return null;

        return ReadNode(root);
    }

    private static void WriteNode(Utf8JsonWriter writer, SlotNode node)
    {
        writer.WriteStartObject();
        writer.WriteString("blueprintId", node.BlueprintId);

        if (node.ChildEntityId.HasValue)
            writer.WriteNumber("childEntityId", node.ChildEntityId.Value);

        if (node.Materials.Count > 0)
        {
            writer.WritePropertyName("materials");
            writer.WriteStartObject();
            foreach (var (slotId, fill) in node.Materials)
            {
                writer.WritePropertyName(slotId);
                writer.WriteStartObject();
                writer.WriteNumber("ledgerId", fill.LedgerId.Value);
                writer.WriteString("mass", fill.Mass.ToString(CultureInfo.InvariantCulture));
                writer.WriteEndObject();
            }
            writer.WriteEndObject();
        }

        if (node.Children.Count > 0)
        {
            writer.WritePropertyName("children");
            writer.WriteStartObject();
            foreach (var (slotId, child) in node.Children)
            {
                writer.WritePropertyName(slotId);
                WriteNode(writer, child);
            }
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    private static SlotNode ReadNode(JsonElement el)
    {
        var bpId = el.GetProperty("blueprintId").GetString()
            ?? throw new FormatException("SlotNode missing blueprintId.");

        long? childEntityId = null;
        if (el.TryGetProperty("childEntityId", out var ceProp) && ceProp.ValueKind == JsonValueKind.Number)
            childEntityId = ceProp.GetInt64();

        var materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal);
        if (el.TryGetProperty("materials", out var matsEl) && matsEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in matsEl.EnumerateObject())
            {
                var ledger = new LedgerId(prop.Value.GetProperty("ledgerId").GetUInt32());
                var massStr = prop.Value.GetProperty("mass").GetString()
                    ?? throw new FormatException($"Slot '{prop.Name}' mass must be a string.");
                var mass = UInt128.Parse(massStr, CultureInfo.InvariantCulture);
                materials[prop.Name] = new MaterialFill(ledger, mass);
            }
        }

        var children = new Dictionary<string, SlotNode>(StringComparer.Ordinal);
        if (el.TryGetProperty("children", out var chEl) && chEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in chEl.EnumerateObject())
                children[prop.Name] = ReadNode(prop.Value);
        }

        return new SlotNode
        {
            BlueprintId = bpId,
            ChildEntityId = childEntityId,
            Materials = materials,
            Children = children,
        };
    }
}
