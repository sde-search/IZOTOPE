using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Infrastructure.Mechanics;

/// <summary>Один перевод компонента со строителя на создаваемую сущность.</summary>
public readonly record struct BuildEntityTransfer(LedgerId Ledger, UInt128 Amount);

/// <summary>Чистый план постройки: запись мира и переводы, без БД и TigerBeetle.</summary>
public sealed record BuildEntityPlan(
    WorldEntityRecord Entity,
    IReadOnlyList<BuildEntityTransfer> Transfers);

/// <summary>Собирает запись сущности и переводы из эффекта постройки.</summary>
public static class BuildEntityPlanner
{
    public static BuildEntityPlan Create(BuildEntityEffect build, long entityId)
    {
        var materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal);
        var transfers = new List<BuildEntityTransfer>();
        var index = 0;
        foreach (var (ledgerId, mass) in build.Components.OrderBy(pair => pair.Key))
        {
            if (mass == UInt128.Zero)
                continue;
            materials["n" + (++index)] = new MaterialFill(new LedgerId(ledgerId), mass);
            transfers.Add(new BuildEntityTransfer(new LedgerId(ledgerId), mass));
        }

        var node = new SlotNode
        {
            BlueprintId = build.BlueprintId,
            Materials = materials,
        };

        return new BuildEntityPlan(
            new WorldEntityRecord
            {
                Id = entityId,
                TemplateName = BlueprintGraphRules.TemplateFor(build.Category),
                DisplayName = string.IsNullOrWhiteSpace(build.DisplayName)
                    ? build.BlueprintId
                    : build.DisplayName.Trim(),
                X = build.X,
                Y = build.Y,
                SlotsJson = BlueprintSerializer.Serialize(node),
                ParentEntityId = build.Parent?.Value is { } parent ? checked((long)parent) : null,
                BlueprintId = build.BlueprintId,
                Properties = build.Properties,
                State = "{}",
            },
            transfers);
    }
}
