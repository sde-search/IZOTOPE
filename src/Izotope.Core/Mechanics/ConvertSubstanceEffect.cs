using Izotope.Core.Constants;

namespace Izotope.Core.Mechanics;

/// <summary>Преобразование вещества на счетах сущности 1:1 без потерь.</summary>
public sealed record ConvertSubstanceEffect(
    EntityId Entity,
    LedgerId From,
    LedgerId To,
    UInt128 Amount,
    string? IdempotencyKey = null,
    UInt128 EntropyDust = default) : MechanicEffect;
