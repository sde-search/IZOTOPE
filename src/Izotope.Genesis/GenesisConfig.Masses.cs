using Izotope.Core.Constants;

namespace Izotope.Genesis;

public sealed partial class GenesisConfig
{
    /// <summary>
    /// Единый источник масс тел — spawn[].mass и playerShip.mass.
    /// Legacy entityMasses (если остался в старом файле) проверяется на согласованность
    /// по каноническим ключам Star/Planet/PlayerShip; legacy-алиасы RockyPlanet/GasPlanet сохраняются.
    /// </summary>
    private void ApplyCanonicalMasses()
    {
        var canonical = DeriveCanonicalMasses(Spawn, PlayerShip);
        foreach (var (key, value) in EntityMasses)
        {
            if (!UInt128.TryParse(value, out var parsed) || parsed == UInt128.Zero)
                throw new InvalidOperationException(
                    $"genesis_config: entityMasses['{key}']='{value}' — некорректная масса.");
            if (canonical.TryGetValue(key, out var expected)
                && parsed != UInt128.Parse(expected))
            {
                throw new InvalidOperationException(
                    $"genesis_config: entityMasses['{key}']={value} расходится с массой {expected} из spawn/playerShip.");
            }
        }

        foreach (var (key, value) in canonical)
            EntityMasses[key] = value;

        if (canonical.TryGetValue(EntityTemplates.Planet, out var planetMass))
        {
            foreach (var alias in new[] { EntityTemplates.RockyPlanet, EntityTemplates.GasPlanet })
            {
                if (!EntityMasses.ContainsKey(alias))
                    EntityMasses[alias] = planetMass;
            }
        }
    }

    /// <summary>Канонические массы: Star/Planet/PlayerShip из spawn и playerShip.</summary>
    private static Dictionary<string, string> DeriveCanonicalMasses(
        IReadOnlyList<SpawnConfig> spawn,
        PlayerShipConfig playerShip)
    {
        var stars = new HashSet<string>(StringComparer.Ordinal);
        var planets = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in spawn)
        {
            var mass = NormalizeMass(entry.Mass, $"spawn '{entry.BlueprintId}' ({entry.Placement})");
            if (string.Equals(entry.Placement, "star", StringComparison.Ordinal))
                stars.Add(mass);
            else if (string.Equals(entry.Placement, "planet", StringComparison.Ordinal))
                planets.Add(mass);
        }

        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (stars.Count == 1)
            result[EntityTemplates.Star] = stars.Single();
        if (planets.Count == 1)
            result[EntityTemplates.Planet] = planets.Single();

        if (!string.IsNullOrWhiteSpace(playerShip.Mass))
            result[EntityTemplates.PlayerShip] = NormalizeMass(playerShip.Mass, "playerShip.mass");
        return result;
    }

    /// <summary>Массы, выведенные из spawn[].mass и playerShip.mass (с алиасами планет).</summary>
    public IReadOnlyDictionary<string, string> DeriveEntityMasses()
    {
        var result = DeriveCanonicalMasses(Spawn, PlayerShip);
        if (result.TryGetValue(EntityTemplates.Planet, out var planetMass))
        {
            result[EntityTemplates.RockyPlanet] = planetMass;
            result[EntityTemplates.GasPlanet] = planetMass;
        }

        return result;
    }

    private static string NormalizeMass(string? raw, string scope)
    {
        if (!UInt128.TryParse(raw?.Trim(), out var mass) || mass == UInt128.Zero)
            throw new InvalidOperationException(
                $"genesis_config: {scope}: некорректная или отсутствующая масса '{raw}'.");
        return mass.ToString();
    }
}
