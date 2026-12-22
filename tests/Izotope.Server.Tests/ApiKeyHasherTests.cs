using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Tests;

/// <summary>
/// Тесты ApiKeyHasher: формат ключа, детерминированность хеша, уникальность.
/// </summary>
public sealed class ApiKeyHasherTests
{
    [Fact]
    public void Generated_key_has_correct_format()
    {
        var (rawKey, hash, prefix) = ApiKeyHasher.Generate();

        // Формат: izo_ + 32 hex символа = 36 символов
        Assert.StartsWith("izo_", rawKey);
        Assert.Equal(36, rawKey.Length);

        // Все символы после izo_ — hex
        var hexPart = rawKey[4..];
        Assert.Matches("^[0-9a-f]{32}$", hexPart);
    }

    [Fact]
    public void Generated_key_prefix_is_first_8_chars()
    {
        var (rawKey, hash, prefix) = ApiKeyHasher.Generate();

        Assert.Equal(rawKey[..8], prefix);
    }

    [Fact]
    public void Hash_is_64_hex_chars()
    {
        var (rawKey, hash, prefix) = ApiKeyHasher.Generate();

        Assert.Equal(64, hash.Length);
        Assert.Matches("^[0-9a-f]{64}$", hash);
    }

    [Fact]
    public void Hash_is_deterministic()
    {
        var key = "izo_a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6";

        var hash1 = ApiKeyHasher.HashSha256Hex(key);
        var hash2 = ApiKeyHasher.HashSha256Hex(key);

        Assert.Equal(hash1, hash2);
    }

    [Fact]
    public void Different_keys_have_different_hashes()
    {
        var key1 = "izo_a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6";
        var key2 = "izo_b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6e7";

        var hash1 = ApiKeyHasher.HashSha256Hex(key1);
        var hash2 = ApiKeyHasher.HashSha256Hex(key2);

        Assert.NotEqual(hash1, hash2);
    }

    [Fact]
    public void Verify_returns_true_for_correct_key()
    {
        var (rawKey, hash, _) = ApiKeyHasher.Generate();

        Assert.True(ApiKeyHasher.Verify(rawKey, hash));
    }

    [Fact]
    public void Verify_returns_false_for_wrong_key()
    {
        var (rawKey, hash, _) = ApiKeyHasher.Generate();

        Assert.False(ApiKeyHasher.Verify(rawKey + "x", hash));
    }

    [Fact]
    public void Multiple_generations_produce_unique_keys()
    {
        var keys = new HashSet<string>();

        for (var i = 0; i < 100; i++)
        {
            var (rawKey, _, _) = ApiKeyHasher.Generate();
            Assert.True(keys.Add(rawKey), $"Duplicate key generated: {rawKey}");
        }
    }
}