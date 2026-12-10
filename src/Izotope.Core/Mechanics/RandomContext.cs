namespace Izotope.Core.Mechanics;

/// <summary>Seed одного объекта: мир + сущность + чертёж + ячейка/поле.</summary>
public sealed class RandomContext
{
    public ulong WorldSeed { get; init; }
    public ulong EntityId { get; init; }
    public string BlueprintId { get; init; } = "";

    public UInt128 SeedFor(string fieldKey, int slotId = 0) =>
        RandomSeed.FromText(BlueprintId, WorldSeed, EntityId, unchecked((ulong)slotId), Hash(fieldKey));

    private static ulong Hash(string text)
    {
        var hash = 14695981039346656037UL;
        foreach (var ch in text)
            hash = (hash ^ ch) * 1099511628211UL;
        return hash;
    }
}
