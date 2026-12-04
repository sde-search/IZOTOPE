using System.Text;

namespace Izotope.Naming;

/// <summary>
/// Детерминированный построитель одного читаемого слова из битов хэша (SplitMix64).
/// Чередует слоги CV (1 согласная + 1 гласная) и CCV (благозвучная пара + 1 гласная).
/// Никогда не ставит 3+ согласных подряд и 2+ гласных подряд.
/// </summary>
public static class SyllableWordBuilder
{
    public static string BuildWord(ulong id, uint wordIndex, int minSyllables = 2, int maxSyllables = 3)
    {
        var state = Mix(id ^ ((ulong)wordIndex * 0x9E3779B97F4A7C15UL) ^ 0xA0761D6478BD642FUL);
        var syllables = minSyllables + (int)(Next(ref state) % (ulong)(maxSyllables - minSyllables + 1));

        var sb = new StringBuilder(10);
        var startsWithVowel = (Next(ref state) % 5) == 0; // 20% слов начинаются с гласной (V + CV...)

        if (startsWithVowel)
        {
            sb.Append(PickVowel(ref state));
        }

        var prevWasCluster = false;
        for (var i = 0; i < syllables; i++)
        {
            // CCV допустим только не сразу после другого CCV (чтобы исключить 3+ согласных подряд)
            var useCluster = !prevWasCluster && (i == 0 ? !startsWithVowel : true) && (Next(ref state) % 4 == 0);
            if (useCluster)
            {
                var pair = PhoneticAlphabet.SoftClusters[Next(ref state) % (ulong)PhoneticAlphabet.SoftClusters.Length];
                sb.Append(pair);
                prevWasCluster = true;
            }
            else
            {
                var c = PhoneticAlphabet.Consonants[Next(ref state) % (ulong)PhoneticAlphabet.Consonants.Length];
                sb.Append(c);
                prevWasCluster = false;
            }

            sb.Append(PickVowel(ref state));
        }

        // 45% слов мягко закрываются одной согласной (например, «Велтор», «Аркон»)
        if ((Next(ref state) % 100) < 45)
        {
            var end = PhoneticAlphabet.SoftEndings[Next(ref state) % (ulong)PhoneticAlphabet.SoftEndings.Length];
            sb.Append(end);
        }

        if (sb.Length > 0)
            sb[0] = char.ToUpperInvariant(sb[0]);

        return sb.ToString();
    }

    public static ulong Mix(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }

    private static ulong Next(ref ulong state)
    {
        state = Mix(state);
        return state;
    }

    private static char PickVowel(ref ulong state) =>
        PhoneticAlphabet.Vowels[Next(ref state) % (ulong)PhoneticAlphabet.Vowels.Length];
}
