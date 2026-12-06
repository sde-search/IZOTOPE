using System.Security.Cryptography;
using System.Text;
using Izotope.Core.Constants;

namespace Izotope.Core.Icons;

/// <summary>
/// Каноническая строка и SHA-256 отпечаток для иконок.
/// Используется для дедупликации в icon_registry.
/// </summary>
public static class IconFingerprint
{
    /// <summary>Каноническая строка для CelestialIcon.</summary>
    public static string CelestialKey(CelestialParams p) =>
        $"cel|v1|{p.Kind}|{p.Radius}|{p.Primary}|{p.Accent}|{p.Pattern}|{p.Rings}|{p.Glow}|{p.Seed}|{p.BgIndex}";

    /// <summary>Каноническая строка для ObjectIcon.</summary>
    public static string ObjectKey(ObjectParams p) =>
        $"obj|v1|{p.Base}|{p.Tier}|{p.Primary}|{p.Accent}|{p.BgIndex}";

    /// <summary>Каноническая строка для SubstanceIcon.</summary>
    public static string SubstanceKey(LedgerId ledgerId, int bgIndex = 232) =>
        $"sub|v1|{ledgerId.Value}|{bgIndex}";

    /// <summary>Каноническая строка для PortraitRenderer.</summary>
    public static string PortraitKey(long seed) =>
        $"prt|v1|{seed}";

    /// <summary>Вычисляет SHA-256 от строки. Возвращает hex-строку (64 символа).</summary>
    public static string ComputeSha256(string canonicalKey)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(canonicalKey));
        return Convert.ToHexStringLower(bytes);
    }
}