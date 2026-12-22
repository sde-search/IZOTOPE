using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Genesis;

/// <summary>Применение базовых настроек мира из админки к конфигурации Genesis.</summary>
public sealed partial class GenesisConfig
{
    /// <summary>
    /// Возвращает копию конфигурации с базовыми настройками из админки:
    /// seed, стартовый протий, количество и массы звёзд/планет в spawn.
    /// </summary>
    public GenesisConfig WithWorldSettings(WorldSettings settings)
    {
        if (Spawn.Count(s => string.Equals(s.Placement, "star", StringComparison.Ordinal)) > 1
            || Spawn.Count(s => string.Equals(s.Placement, "planet", StringComparison.Ordinal)) > 1)
        {
            throw new InvalidOperationException("genesis_config: поддержано не больше одного spawn star и одного spawn planet.");
        }

        var spawn = new List<SpawnConfig>();
        var starApplied = false;
        var planetApplied = false;
        foreach (var entry in Spawn)
        {
            if (string.Equals(entry.Placement, "star", StringComparison.Ordinal))
            {
                spawn.Add(new SpawnConfig
                {
                    BlueprintId = entry.BlueprintId,
                    Count = starApplied ? 0 : settings.Stars,
                    Mass = settings.StarMass,
                    Placement = entry.Placement,
                });
                starApplied = true;
                continue;
            }

            if (string.Equals(entry.Placement, "planet", StringComparison.Ordinal))
            {
                spawn.Add(new SpawnConfig
                {
                    BlueprintId = entry.BlueprintId,
                    Count = planetApplied ? 0 : settings.Planets,
                    Mass = settings.PlanetMass,
                    Placement = entry.Placement,
                });
                planetApplied = true;
                continue;
            }

            spawn.Add(entry);
        }

        if (!starApplied)
            throw new InvalidOperationException("genesis_config: нет spawn с placement=star.");
        if (!planetApplied && settings.Planets > 0)
            throw new InvalidOperationException("genesis_config: нет spawn с placement=planet.");

        var masses = new Dictionary<string, string>(
            DeriveCanonicalMasses(spawn, PlayerShip), StringComparer.Ordinal);
        if (masses.TryGetValue(EntityTemplates.Planet, out var newPlanetMass))
        {
            masses[EntityTemplates.RockyPlanet] = newPlanetMass;
            masses[EntityTemplates.GasPlanet] = newPlanetMass;
        }

        return new GenesisConfig
        {
            Seed = settings.Seed,
            PrecursorBudgets = new Dictionary<string, string>(PrecursorBudgets, StringComparer.Ordinal),
            StarterShipProtium = settings.StarterProtium,
            World = World,
            PerlinNoise = PerlinNoise,
            StarGeneration = StarGeneration,
            PlanetGeneration = PlanetGeneration,
            PlayerShip = PlayerShip,
            SpiralGalaxy = SpiralGalaxy,
            EntityMasses = masses,
            EnvironmentMasses = new Dictionary<string, string>(EnvironmentMasses, StringComparer.Ordinal),
            Spawn = spawn,
        };
    }
}
