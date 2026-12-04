namespace Izotope.Naming;

/// <summary>
/// Автономный детерминированный генератор названий и имён по ID сущности.
/// Не зависит от БД, сети и игровой логики.
/// </summary>
public static class IdNameGenerator
{
    public static string Generate(long id, NameKind kind) =>
        Generate(unchecked((ulong)id), kind);

    public static string Generate(ulong id, NameKind kind)
    {
        var salt = (uint)kind * 101u;
        return kind switch
        {
            NameKind.Star => SyllableWordBuilder.BuildWord(id, salt + 1, minSyllables: 2, maxSyllables: 3),

            NameKind.Planet =>
                $"{SyllableWordBuilder.BuildWord(id, salt + 1, minSyllables: 2, maxSyllables: 3)} " +
                $"{1 + (SyllableWordBuilder.Mix(id ^ 0x55AAUL) % 9)}",

            NameKind.Civilization =>
                $"{SyllableWordBuilder.BuildWord(id, salt + 1, minSyllables: 2, maxSyllables: 3)} " +
                $"{SyllableWordBuilder.BuildWord(id, salt + 2, minSyllables: 2, maxSyllables: 3)}",

            NameKind.Player =>
                $"{SyllableWordBuilder.BuildWord(id, salt + 1, minSyllables: 2, maxSyllables: 3)} " +
                $"{SyllableWordBuilder.BuildWord(id, salt + 2, minSyllables: 2, maxSyllables: 3)} " +
                $"{SyllableWordBuilder.BuildWord(id, salt + 3, minSyllables: 2, maxSyllables: 3)}",

            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown NameKind"),
        };
    }
}
