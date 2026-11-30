using System.Text;

namespace Izotope.Genesis;

/// <summary>
/// Генерирует детерминированные буквенно-цифровые имена для сущностей.
/// Формат: "&lt;префикс&gt;-XXXX", где XXXX — 4 символа из алфавита A-Z, 0-9.
/// </summary>
public sealed class NameGenerator
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

    private readonly int _seed;

    public NameGenerator(int seed)
    {
        _seed = seed;
    }

    /// <summary>
    /// Генерирует имя для сущности с указанным префиксом и индексом.
    /// </summary>
    public string Generate(string prefix, int index)
    {
        var rng = new System.Random(_seed ^ (int)(index * 0x9E3779B9));
        var sb = new StringBuilder(prefix, 8);
        sb.Append('-');

        for (var i = 0; i < 4; i++)
        {
            sb.Append(Alphabet[rng.Next(Alphabet.Length)]);
        }

        return sb.ToString();
    }
}