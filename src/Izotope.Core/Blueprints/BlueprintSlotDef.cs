using Izotope.Core.Constants;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Описание одного слота внутри чертежа (материального или модульного).
/// </summary>
public sealed class BlueprintSlotDef
{
    public required string SlotId { get; init; }
    public required SlotKind Kind { get; init; }
    public bool Required { get; init; } = true;

    /// <summary>Для SlotKind.Module: категория вложенного чертежа (например, "Hull", "Engine", "Scanner").</summary>
    public string? AcceptsCategory { get; init; }

    /// <summary>Для SlotKind.Material: разрешённые вещества (пусто = любое вещество).</summary>
    public IReadOnlyList<LedgerId> AllowedLedgers { get; init; } = [];

    /// <summary>Для SlotKind.Material: минимальная и максимальная масса в квантах UInt128.</summary>
    public UInt128 MinMass { get; init; } = UInt128.Zero;
    public UInt128 MaxMass { get; init; } = UInt128.MaxValue;
}
