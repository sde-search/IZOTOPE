using System.Security.Cryptography;
using System.Text;

namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Генерация криптостойких API-ключей и расчёт SHA-256 хеша.
/// Формат ключа: izo_XXXX… (префикс + 32 hex-символа = 36 символов всего).
/// </summary>
public static class ApiKeyHasher
{
    private const string Prefix = "izo_";
    private const int HexLength = 32;

    /// <summary>
    /// Генерирует новый API-ключ и возвращает (сыройКлюч, sha256Hex, префикс).
    /// </summary>
    public static (string RawKey, string Hash, string Prefix) Generate()
    {
        var hexChars = "0123456789abcdef".ToCharArray();
        var randomBytes = RandomNumberGenerator.GetBytes(HexLength / 2);
        var hex = new StringBuilder(HexLength);

        foreach (var b in randomBytes)
        {
            hex.Append(hexChars[b >> 4]);
            hex.Append(hexChars[b & 0xF]);
        }

        var rawKey = Prefix + hex.ToString();
        return (rawKey, HashSha256Hex(rawKey), rawKey[..8]);
    }

    /// <summary>
    /// Вычисляет SHA-256 хеш от ключа и возвращает hex-строку.
    /// </summary>
    public static string HashSha256Hex(string key)
    {
        var bytes = Encoding.UTF8.GetBytes(key);
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexStringLower(hash);
    }

    /// <summary>
    /// Проверяет, подходит ли сырой ключ под ожидаемый хеш.
    /// </summary>
    public static bool Verify(string rawKey, string expectedHash)
    {
        var hash = HashSha256Hex(rawKey);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(hash),
            Encoding.UTF8.GetBytes(expectedHash));
    }
}