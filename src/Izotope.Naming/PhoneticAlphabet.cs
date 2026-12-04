namespace Izotope.Naming;

/// <summary>
/// Фонетический латинский алфавит и белый список благозвучных пар согласных.
/// Гарантирует читаемые, не бредовые названия без 3+ согласных подряд и 2+ гласных подряд.
/// </summary>
public static class PhoneticAlphabet
{
    public static readonly char[] Vowels = ['a', 'e', 'i', 'o', 'u'];

    public static readonly char[] Consonants =
        ['b', 'c', 'd', 'f', 'g', 'k', 'l', 'm', 'n', 'p', 'r', 's', 't', 'v', 'z'];

    public static readonly string[] SoftClusters =
    [
        "br", "cr", "dr", "fl", "fr", "gl", "gr",
        "kl", "kr", "pl", "pr", "sc", "sk", "sl",
        "sm", "sn", "sp", "st", "tr", "vr",
    ];

    public static readonly char[] SoftEndings = ['n', 'r', 'l', 's', 't', 'm', 'k', 'v', 'x'];

    public static bool IsVowel(char c)
    {
        var lower = char.ToLowerInvariant(c);
        for (var i = 0; i < Vowels.Length; i++)
            if (Vowels[i] == lower) return true;
        return false;
    }
}
