using System.Text;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Стабильный идентификатор лабораторного чертежа. Не пересекается с чертежами из кода.
/// </summary>
public static class CustomBlueprintId
{
    public const string Prefix = "bp_lab_";

    public static bool IsLabId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length is < 8 or > 48 || !id.StartsWith(Prefix, StringComparison.Ordinal))
            return false;

        for (var i = Prefix.Length; i < id.Length; i++)
        {
            var c = id[i];
            if (c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '_'))
                return false;
        }

        return true;
    }

    public static string FromName(string name)
    {
        var source = name.Trim();
        var slug = new StringBuilder();
        var pendingUnderscore = false;
        foreach (var ch in source.ToLowerInvariant())
        {
            if (ch is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                if (pendingUnderscore && slug.Length > 0)
                    slug.Append('_');
                pendingUnderscore = false;
                slug.Append(ch);
                if (slug.Length >= 24)
                    break;
            }
            else
            {
                pendingUnderscore = true;
            }
        }

        var body = slug.Length == 0 ? "n" : slug.ToString().Trim('_');
        return $"{Prefix}{body}_{HashHex(source)}";
    }

    private static string HashHex(string text)
    {
        uint hash = 2166136261;
        foreach (var ch in text)
            hash = (hash ^ ch) * 16777619;
        return hash.ToString("x8");
    }
}
