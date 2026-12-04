namespace Izotope.Core.Simulation;

/// <summary>
/// Локальный очаг редких веществ в галактике.
/// Kind: 0 = QuantumRift (MagnetarCrust, MetallicHydrogen),
///       1 = SupernovaScar (RadShale, MagnetarCrust).
/// </summary>
public readonly record struct RareHotspot(
    long X,
    long Y,
    long Radius,
    byte Kind);
