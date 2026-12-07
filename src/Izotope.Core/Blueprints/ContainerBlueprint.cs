using Izotope.Core.Constants;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Грузовой контейнер: оболочка из Опоры и слот любого вещества без верхнего предела.
/// </summary>
public static class ContainerBlueprint
{
    public const string Id = "bp_container_standard";

    public static void Register(BlueprintRegistry registry)
    {
        registry.Register(new BlueprintDefinition
        {
            BlueprintId = Id,
            Category = "Container",
            ResultTemplate = EntityTemplates.Container,
            Slots =
            [
                new()
                {
                    SlotId = "shell",
                    Kind = SlotKind.Material,
                    Required = true,
                    AllowedLedgers = [SubstanceLedgers.Anchor],
                    MinMass = 1,
                    MaxMass = 1_000_000,
                },
                new()
                {
                    SlotId = "cargo",
                    Kind = SlotKind.Material,
                    Required = false,
                    AllowedLedgers = [],
                    MinMass = UInt128.Zero,
                    MaxMass = UInt128.MaxValue,
                },
            ],
        });
    }
}
