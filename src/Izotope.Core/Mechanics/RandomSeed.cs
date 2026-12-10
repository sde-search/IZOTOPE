namespace Izotope.Core.Mechanics;

/// <summary>Детерминированный 128-битный seed из нескольких чисел и строк.</summary>
public static class RandomSeed
{
    private static readonly UInt128 Offset = new(0xCBF29CE484222325UL, 0x9E3779B97F4A7C15UL);
    private static readonly UInt128 Prime = new(0x100000001B3UL, 0x100000001B3UL);

    public static UInt128 From(params ulong[] parts)
    {
        var hash = Offset;
        foreach (var part in parts)
        {
            for (var i = 0; i < 8; i++)
            {
                hash ^= (byte)(part >> (i * 8));
                hash *= Prime;
            }
        }

        return hash;
    }

    public static UInt128 FromText(string? text, params ulong[] parts)
    {
        var hash = From(parts);
        foreach (var ch in text ?? "")
        {
            hash ^= (byte)ch;
            hash *= Prime;
        }

        return hash;
    }
}
