namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Допустимое вещество добычи канала для UI: LedgerId и имя.</summary>
public sealed class MiningSubstanceOption
{
    public uint LedgerId { get; init; }
    public string Name { get; init; } = "";
}
