namespace Izotope.Core.Constants;

/// <summary>
/// Константы LedgerId для всех 58 веществ в TigerBeetle (4 яруса).
/// Единственный источник правды — docs/substances.md.
/// </summary>
public static class SubstanceLedgers
{
    // === Ярус 0: 8 прекурсоров (1..8) ===
    public static readonly LedgerId Anchor   = new(1);
    public static readonly LedgerId Flow     = new(2);
    public static readonly LedgerId Bond     = new(3);
    public static readonly LedgerId Boundary = new(4);
    public static readonly LedgerId Impulse  = new(5);
    public static readonly LedgerId Decay    = new(6);
    public static readonly LedgerId Signal   = new(7);
    public static readonly LedgerId Anomaly  = new(8);

    public static readonly IReadOnlyList<LedgerId> AllPrecursors =
        [Anchor, Flow, Bond, Boundary, Impulse, Decay, Signal, Anomaly];

    // === Ярус 1: 12 первичных соединений (101..112) ===
    public static readonly LedgerId Protium  = new(101);
    public static readonly LedgerId Aqua     = new(102);
    public static readonly LedgerId Ferrum   = new(103);
    public static readonly LedgerId Silicium = new(104);
    public static readonly LedgerId Carbon   = new(105);
    public static readonly LedgerId Nebulite = new(106);
    public static readonly LedgerId Plasmite = new(107);
    public static readonly LedgerId Isotope  = new(108);
    public static readonly LedgerId Aegis    = new(109);
    public static readonly LedgerId Catalyst = new(110);
    public static readonly LedgerId Cryogen  = new(111);
    public static readonly LedgerId Xenium   = new(112);

    public static readonly IReadOnlyList<LedgerId> Tier1 =
        [Protium, Aqua, Ferrum, Silicium, Carbon, Nebulite, Plasmite, Isotope, Aegis, Catalyst, Cryogen, Xenium];

    // === Ярус 2: 16 промышленных материалов (201..216) ===
    public static readonly LedgerId Bullder     = new(201);
    public static readonly LedgerId Circuit     = new(202);
    public static readonly LedgerId Lithos      = new(203);
    public static readonly LedgerId Substrate   = new(204);
    public static readonly LedgerId Vita        = new(205);
    public static readonly LedgerId Helios      = new(206);
    public static readonly LedgerId Polymer     = new(207);
    public static readonly LedgerId Supercond   = new(208);
    public static readonly LedgerId RadCore     = new(209);
    public static readonly LedgerId AeroGel     = new(210);
    public static readonly LedgerId BioGel      = new(211);
    public static readonly LedgerId SynthGas    = new(212);
    public static readonly LedgerId ArmorPlate  = new(213);
    public static readonly LedgerId QuantumLens = new(214);
    public static readonly LedgerId HyperFuel   = new(215);
    public static readonly LedgerId Slag        = new(216);

    public static readonly IReadOnlyList<LedgerId> Tier2 =
    [
        Bullder, Circuit, Lithos, Substrate, Vita, Helios, Polymer, Supercond,
        RadCore, AeroGel, BioGel, SynthGas, ArmorPlate, QuantumLens, HyperFuel, Slag,
    ];

    // === Ярус 3: 22 природных конгломерата (301..322) ===
    public static readonly LedgerId SolarCore         = new(301);
    public static readonly LedgerId CoronaPlasma      = new(302);
    public static readonly LedgerId MagnetarCrust     = new(303);
    public static readonly LedgerId DwarfAsh          = new(304);
    public static readonly LedgerId BasaltRegolith    = new(305);
    public static readonly LedgerId IronVeins         = new(306);
    public static readonly LedgerId SilicateSand      = new(307);
    public static readonly LedgerId RadShale          = new(308);
    public static readonly LedgerId FertileSilt       = new(309);
    public static readonly LedgerId Permafrost        = new(310);
    public static readonly LedgerId CloudGas          = new(311);
    public static readonly LedgerId StormAmmonia      = new(312);
    public static readonly LedgerId MetallicHydrogen  = new(313);
    public static readonly LedgerId DeepCoreSlurry    = new(314);
    public static readonly LedgerId Chondrite         = new(315);
    public static readonly LedgerId CometIce          = new(316);
    public static readonly LedgerId VoidDust          = new(317);
    public static readonly LedgerId DerelictScrap     = new(318);
    public static readonly LedgerId XenoCrystal       = new(319);
    public static readonly LedgerId SporeAmber        = new(320);
    public static readonly LedgerId TachyonCondensate = new(321);
    public static readonly LedgerId EntropyShard      = new(322);

    public static readonly IReadOnlyList<LedgerId> Tier3 =
    [
        SolarCore, CoronaPlasma, MagnetarCrust, DwarfAsh,
        BasaltRegolith, IronVeins, SilicateSand, RadShale, FertileSilt, Permafrost,
        CloudGas, StormAmmonia, MetallicHydrogen, DeepCoreSlurry,
        Chondrite, CometIce, VoidDust, DerelictScrap,
        XenoCrystal, SporeAmber, TachyonCondensate, EntropyShard,
    ];

    /// <summary>Все 50 составных веществ (Ярусы 1–3).</summary>
    public static readonly IReadOnlyList<LedgerId> AllCompounds =
        [.. Tier1, .. Tier2, .. Tier3];

    /// <summary>Все 58 веществ реестра (Ярусы 0–3).</summary>
    public static readonly IReadOnlyList<LedgerId> AllSubstances =
        [.. AllPrecursors, .. Tier1, .. Tier2, .. Tier3];

    public static int GetTier(LedgerId id) => id.Value switch
    {
        >= 1 and <= 8 => 0,
        >= 101 and <= 112 => 1,
        >= 201 and <= 216 => 2,
        >= 301 and <= 322 => 3,
        _ => throw new ArgumentOutOfRangeException(nameof(id), $"Unknown substance ledger {id.Value}"),
    };
}
