using Izotope.Core.Constants;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Фабрика канонического дерева слотов стартового корабля (5 000 000 квантов:
/// 3 500 000 Bullder + 1 000 000 Circuit + 500 000 Vita — строго совпадает с EntityCompositions).
/// </summary>
public static class StarterShipBlueprintFactory
{
    public static SlotNode CreateStarterShip() => new()
    {
        BlueprintId = BlueprintRegistry.ShipStarterId,
        Children = new Dictionary<string, SlotNode>(StringComparer.Ordinal)
        {
            ["hull"] = new()
            {
                BlueprintId = BlueprintRegistry.HullStandardId,
                Materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal)
                {
                    ["frame"] = new(SubstanceLedgers.Bullder, 2_500_000),
                },
            },
            ["engine"] = new()
            {
                BlueprintId = BlueprintRegistry.EngineProtiumId,
                Materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal)
                {
                    ["chamber"] = new(SubstanceLedgers.Bullder, 500_000),
                },
            },
            ["scanner"] = new()
            {
                BlueprintId = BlueprintRegistry.ScannerModularId,
                Materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal)
                {
                    ["logic"] = new(SubstanceLedgers.Circuit, 1_000_000),
                },
            },
            ["tank"] = new()
            {
                BlueprintId = BlueprintRegistry.TankStandardId,
                Materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal)
                {
                    ["shell"] = new(SubstanceLedgers.Bullder, 500_000),
                },
            },
            ["lifesupport"] = new()
            {
                BlueprintId = BlueprintRegistry.LifeSupportBasicId,
                Materials = new Dictionary<string, MaterialFill>(StringComparer.Ordinal)
                {
                    ["crew"] = new(SubstanceLedgers.Vita, 500_000),
                },
            },
        },
    };
}
