using Izotope.Core.Constants;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Заполнение одного листового материального слота (вещество + масса в квантах UInt128).
/// </summary>
public readonly record struct MaterialFill(LedgerId LedgerId, UInt128 Mass);
