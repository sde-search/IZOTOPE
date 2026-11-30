namespace Izotope.Core.Constants;

/// <summary>
/// Константы LedgerId для всех веществ в TigerBeetle.
/// Прекурсоры 1..8, соединения 101..109.
/// Полный реестр — в docs/substances.md.
/// </summary>
public static class SubstanceLedgers
{
    // === Прекурсоры (LedgerId 1..8) ===
    public static readonly LedgerId Anchor    = new(1);
    public static readonly LedgerId Flow      = new(2);
    public static readonly LedgerId Bond      = new(3);
    public static readonly LedgerId Boundary  = new(4);
    public static readonly LedgerId Impulse   = new(5);
    public static readonly LedgerId Decay     = new(6);
    public static readonly LedgerId Signal    = new(7);
    public static readonly LedgerId Anomaly   = new(8);

    /// <summary>Все 8 прекурсоров для итерации.</summary>
    public static readonly IReadOnlyList<LedgerId> AllPrecursors =
        [Anchor, Flow, Bond, Boundary, Impulse, Decay, Signal, Anomaly];

    // === Соединения (LedgerId 101..109) ===
    public static readonly LedgerId Protium   = new(101);
    public static readonly LedgerId Bullder   = new(102);
    public static readonly LedgerId Circuit   = new(103);
    public static readonly LedgerId Aqua      = new(104);
    public static readonly LedgerId Nebulite  = new(105);
    public static readonly LedgerId Lithos    = new(106);
    public static readonly LedgerId Substrate = new(107);
    public static readonly LedgerId Vita      = new(108);
    public static readonly LedgerId Helios    = new(109);

    /// <summary>Все 9 соединений для итерации.</summary>
    public static readonly IReadOnlyList<LedgerId> AllCompounds =
        [Protium, Bullder, Circuit, Aqua, Nebulite, Lithos, Substrate, Vita, Helios];
}