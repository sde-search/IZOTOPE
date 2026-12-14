using Izotope.Core.Constants;

namespace Izotope.Core.Blueprints;

/// <summary>Ячейка чертежа для раскладки массы: id, вещество и вес в квантах.</summary>
public readonly record struct BlueprintCellRef(int Id, LedgerId LedgerId, UInt128 Mass);
