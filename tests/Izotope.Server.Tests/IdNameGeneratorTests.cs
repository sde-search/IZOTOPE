using Izotope.Naming;

namespace Izotope.Server.Tests;

public sealed class IdNameGeneratorTests
{
    [Fact]
    public void Generator_is_deterministic_for_same_id_and_kind()
    {
        foreach (var kind in Enum.GetValues<NameKind>())
        {
            var a = IdNameGenerator.Generate(123456UL, kind);
            var b = IdNameGenerator.Generate(123456UL, kind);
            Assert.Equal(a, b);
        }
    }

    [Fact]
    public void Formats_match_expected_word_counts()
    {
        var star = IdNameGenerator.Generate(1001UL, NameKind.Star);
        Assert.Single(star.Split(' '));

        var planetParts = IdNameGenerator.Generate(2002UL, NameKind.Planet).Split(' ');
        Assert.Equal(2, planetParts.Length);
        Assert.True(int.TryParse(planetParts[1], out var digit) && digit is >= 1 and <= 9);

        var civParts = IdNameGenerator.Generate(3003UL, NameKind.Civilization).Split(' ');
        Assert.Equal(2, civParts.Length);

        var playerParts = IdNameGenerator.Generate(4004UL, NameKind.Player).Split(' ');
        Assert.Equal(3, playerParts.Length);
    }

    [Fact]
    public void Phonetic_rules_hold_across_10000_ids_no_triple_consonants_or_double_vowels()
    {
        for (ulong id = 1; id <= 10_000; id++)
        {
            var word = IdNameGenerator.Generate(id, NameKind.Star);
            var consonantsInRow = 0;
            var vowelsInRow = 0;

            foreach (var ch in word)
            {
                Assert.True((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z'), $"Non-Latin char '{ch}' in '{word}'");
                if (PhoneticAlphabet.IsVowel(ch))
                {
                    vowelsInRow++;
                    consonantsInRow = 0;
                    Assert.True(vowelsInRow <= 1, $"Double vowel in '{word}' (id={id})");
                }
                else
                {
                    consonantsInRow++;
                    vowelsInRow = 0;
                    Assert.True(consonantsInRow <= 2, $"Triple consonant in '{word}' (id={id})");
                }
            }
        }
    }
}
