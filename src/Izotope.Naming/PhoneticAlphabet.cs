namespace Izotope.Naming;

/// <summary>
/// Фонетический алфавит и белый список благозвучных пар согласных.
/// Гарантирует читаемые, не бредовые названия без 3+ согласных подряд.
/// </summary>
public static class PhoneticAlphabet
{
    public static readonly char[] Vowels = ['а', 'е', 'и', 'о', 'у'];

    public static readonly char[] Consonants = ['б', 'в', 'г', 'д', 'ж', 'з', 'к', 'л', 'м', 'н', 'п', 'р', 'с', 'т'];

    public static readonly string[] SoftClusters =
    [
        "бр", "вл", "вр", "гл", "гр", "др", "зв",
        "кл", "кр", "пл", "пр", "ск", "сл", "см",
        "сн", "сп", "ст", "тр", "фр",
    ];

    public static readonly char[] SoftEndings = ['н', 'р', 'л', 'с', 'т', 'м', 'к'];

    public static bool IsVowel(char c)
    {
        var lower = char.ToLowerInvariant(c);
        for (var i = 0; i < Vowels.Length; i++)
            if (Vowels[i] == lower) return true;
        return false;
    }
}
