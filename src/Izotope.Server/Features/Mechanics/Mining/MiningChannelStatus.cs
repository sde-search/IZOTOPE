namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Состояние одного канала `mining.tN` на сущности.</summary>
public sealed class MiningChannelStatus
{
    public string Key { get; init; } = "";
    public int Tier { get; init; }
    public bool Enabled { get; init; } = true;
    public bool Covered { get; init; }
    public int EfficiencyPermille { get; init; }
    public uint PowerSubstance { get; init; }
    public int PowerSharePermille { get; init; }
    public long RadiusDays { get; init; }
    public long RadiusUnits { get; init; }
    public uint? SelectedSubstance { get; init; }
    public string? SelectedSubstanceName { get; init; }
    public IReadOnlyList<MiningSubstanceOption> AllowedSubstances { get; init; } = [];
    public string NominalRatePerHour { get; init; } = "0";
    public string EffectiveNumeratorPerHour { get; init; } = "0";
    public string EffectiveRateMilliPerHour { get; init; } = "0";
    public MiningProgressStatus Progress { get; init; } = new();
    public MiningTargetStatus? Target { get; init; }
    public MiningDestinationStatus Destination { get; init; } = new();
    public IReadOnlyList<string> BlockedReasons { get; init; } = [];
}
