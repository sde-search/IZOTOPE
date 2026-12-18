using Izotope.Core.Blueprints;
using Izotope.Core.Constants;

namespace Izotope.Core.Mechanics;

/// <summary>
/// Создать сущность из состава заказа и перевести компоненты со строителя.
/// Id сущности выделяет обработчик через репозиторий.
/// </summary>
public sealed record BuildEntityEffect(
    EntityId Builder,
    string BlueprintId,
    string DisplayName,
    string Category,
    long X,
    long Y,
    EntityId? Parent,
    IReadOnlyDictionary<uint, UInt128> Components,
    IReadOnlyList<string> Properties,
    IReadOnlyList<BlueprintCellRef> Cells,
    ulong? ControllerPlayerId = null) : MechanicEffect
{
    /// <summary>Откуда списывать компоненты; null — строитель.</summary>
    public EntityId? ComponentsFrom { get; init; }
}
