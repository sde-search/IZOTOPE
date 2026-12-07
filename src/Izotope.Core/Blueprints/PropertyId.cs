using System.Text;

namespace Izotope.Core.Blueprints;

/// <summary>Стабильный идентификатор черновика свойства.</summary>
public static class PropertyId
{
    public const string Prefix = "prop_";

    public static bool IsDraftId(string? id) =>
        !string.IsNullOrWhiteSpace(id) && id.StartsWith(Prefix, StringComparison.Ordinal);

    public static string FromTitle(string title)
    {
        var slug = new StringBuilder();
        var pending = false;
        foreach (var ch in title.Trim().ToLowerInvariant())
        {
            if (ch is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                if (pending && slug.Length > 0)
                    slug.Append('_');
                pending = false;
                slug.Append(ch);
                if (slug.Length >= 24)
                    break;
            }
            else
            {
                pending = true;
            }
        }

        var body = slug.Length == 0 ? "n" : slug.ToString().Trim('_');
        uint hash = 2166136261;
        foreach (var ch in title.Trim())
            hash = (hash ^ ch) * 16777619;
        return $"{Prefix}{body}_{hash:x8}";
    }
}
