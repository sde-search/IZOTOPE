using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Чистая сборка карточки сущности: состав из <c>world_entities.slots</c> через
/// <see cref="BlueprintSerializer"/> и <see cref="BlueprintValidator.FlattenTotalMaterials"/>.
/// Не ходит в БД, поэтому проверяется юнит-тестами.
/// <para>
/// <c>slots</c> — проектный состав чертежа, а не текущие балансы леджера: добыча,
/// сгорание топлива и крафт меняют счета, не переписывая ячейки. Карточка поэтому
/// показывает установленную конструкцию; живые остатки читаются из леджера.
/// </para>
/// </summary>
public static class WorldEntityCompositionMath
{
    /// <summary>
    /// Карточка сущности. Пустые или битые слоты дают <c>composition: []</c> и <c>totalMass: 0</c>,
    /// сама сущность при этом остаётся доступной.
    /// </summary>
    public static WorldEntityDetailsDto Describe(WorldEntityRecord record, GlyphCodec codec)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(codec);

        var composition = new List<EntityCompositionLineDto>();
        var total = UInt128.Zero;

        var node = TryDeserialize(record.SlotsJson);
        if (node != null)
        {
            foreach (var (substance, mass) in BlueprintValidator
                         .FlattenTotalMaterials(node)
                         .OrderBy(pair => pair.Key.Value))
            {
                composition.Add(new EntityCompositionLineDto
                {
                    LedgerId = substance.Value.ToString(CultureInfo.InvariantCulture),
                    Name = SubstanceNames.GetName(substance),
                    Amount = new QuantumMass(mass),
                });
                total += mass;
            }
        }

        return new WorldEntityDetailsDto
        {
            Id = new EntityId((ulong)record.Id),
            Name = record.DisplayName,
            TemplateName = record.TemplateName,
            BlueprintId = record.BlueprintId,
            ParentEntityId = record.ParentEntityId is { } parent ? new EntityId((ulong)parent) : null,
            Glyph = codec.EncodeStable(record.X, record.Y),
            TotalMass = new QuantumMass(total),
            Composition = composition,
            Properties = record.Properties,
        };
    }

    /// <summary>Битый JSON слотов не должен ломать карточку: считаем его пустым.</summary>
    private static SlotNode? TryDeserialize(string? slotsJson)
    {
        if (string.IsNullOrWhiteSpace(slotsJson))
            return null;

        try
        {
            return BlueprintSerializer.Deserialize(slotsJson);
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or FormatException or InvalidOperationException)
        {
            return null;
        }
    }
}
