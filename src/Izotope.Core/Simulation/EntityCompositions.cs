using Izotope.Core.Constants;

namespace Izotope.Core.Simulation;

/// <summary>
/// Целочисленный состав космических тел и сред (без float/double/decimal).
/// Звёзды и планеты состоят из конгломератов Яруса 3 (301..314),
/// корабль — изделие из Яруса 2 (201, 202, 205) + стартовый протий (101).
/// </summary>
public static class EntityCompositions
{
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<(LedgerId Substance, ulong Weight)>> ByTemplate =
        new Dictionary<string, IReadOnlyList<(LedgerId Substance, ulong Weight)>>(StringComparer.Ordinal)
        {
            [EntityTemplates.Star] =
            [
                (SubstanceLedgers.SolarCore, 60),
                (SubstanceLedgers.CoronaPlasma, 30),
                (SubstanceLedgers.MagnetarCrust, 5),
                (SubstanceLedgers.DwarfAsh, 5),
            ],
            [EntityTemplates.RockyPlanet] =
            [
                (SubstanceLedgers.BasaltRegolith, 45),
                (SubstanceLedgers.IronVeins, 20),
                (SubstanceLedgers.SilicateSand, 15),
                (SubstanceLedgers.RadShale, 5),
                (SubstanceLedgers.FertileSilt, 10),
                (SubstanceLedgers.Permafrost, 5),
            ],
            [EntityTemplates.GasPlanet] =
            [
                (SubstanceLedgers.CloudGas, 50),
                (SubstanceLedgers.StormAmmonia, 25),
                (SubstanceLedgers.MetallicHydrogen, 15),
                (SubstanceLedgers.DeepCoreSlurry, 10),
            ],
            [EntityTemplates.PlayerShip] =
            [
                (SubstanceLedgers.Bullder, 70),
                (SubstanceLedgers.Circuit, 20),
                (SubstanceLedgers.Vita, 10),
            ],
        };

    /// <summary>
    /// Привязка конгломератов сред Яруса 3 (315..322) к системным счетам сред.
    /// </summary>
    public static readonly IReadOnlyList<(string BodyKind, EntityId EntityId, LedgerId Substance)> Environments =
    [
        ("Asteroids",     SystemEntityIds.EnvironmentAsteroids,     SubstanceLedgers.Chondrite),
        ("Comets",        SystemEntityIds.EnvironmentComets,        SubstanceLedgers.CometIce),
        ("VoidDust",      SystemEntityIds.EnvironmentVoidDust,      SubstanceLedgers.VoidDust),
        ("DerelictScrap", SystemEntityIds.EnvironmentDerelictScrap, SubstanceLedgers.DerelictScrap),
        ("Anomaly",       SystemEntityIds.EnvironmentAnomalies,     SubstanceLedgers.XenoCrystal),
        ("Anomaly",       SystemEntityIds.EnvironmentAnomalies,     SubstanceLedgers.SporeAmber),
        ("Anomaly",       SystemEntityIds.EnvironmentAnomalies,     SubstanceLedgers.TachyonCondensate),
        ("Anomaly",       SystemEntityIds.EnvironmentAnomalies,     SubstanceLedgers.EntropyShard),
    ];
}
