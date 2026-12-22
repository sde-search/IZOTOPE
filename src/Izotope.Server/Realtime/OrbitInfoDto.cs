using System.Globalization;
using System.Text.Json.Serialization;
using Izotope.Core.Simulation;

namespace Izotope.Server.Realtime;

/// <summary>Относительные параметры орбиты открытой планеты (без сырых координат).</summary>
public sealed record OrbitInfoDto
{
    [JsonPropertyName("starEntityId")]
    public required string StarEntityId { get; init; }

    [JsonPropertyName("radius")]
    public long Radius { get; init; }

    [JsonPropertyName("periodHours")]
    public long PeriodHours { get; init; }

    [JsonPropertyName("phasePermille")]
    public int PhasePermille { get; init; }

    [JsonPropertyName("epochTurn")]
    public long EpochTurn { get; init; }

    public static OrbitInfoDto? TryCreate(string? stateJson)
    {
        if (!OrbitStateJson.TryRead(stateJson, out var orbit) || orbit == null || !orbit.IsValid)
            return null;
        return new OrbitInfoDto
        {
            StarEntityId = orbit.StarId.ToString(CultureInfo.InvariantCulture),
            Radius = orbit.Radius,
            PeriodHours = orbit.PeriodTurns,
            PhasePermille = orbit.PhasePermille,
            EpochTurn = orbit.EpochTurn,
        };
    }
}
