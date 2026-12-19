using System.Reflection;

namespace Izotope.Core.Constants;

/// <summary>
/// Единая версия приложения. Источник — Directory.Build.targets (InformationalVersion = 0.0.N+sha).
/// </summary>
public static class AppVersion
{
    private static string Informational =>
        typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion ?? string.Empty;

    /// <summary>Версия без хэша: 0.0.N (fallback 0.0.0).</summary>
    public static string Number
    {
        get
        {
            var value = Informational.Split('+')[0].Trim();
            return value.Length > 0 ? value : "0.0.0";
        }
    }

    /// <summary>Полный SHA коммита из InformationalVersion (часть после '+'), иначе пусто.</summary>
    public static string Commit
    {
        get
        {
            var index = Informational.IndexOf('+');
            return index >= 0 ? Informational[(index + 1)..].Trim() : string.Empty;
        }
    }

    /// <summary>Короткий хэш — первые 7 символов Commit (иначе пусто).</summary>
    public static string CommitShort =>
        Commit.Length > 7 ? Commit[..7] : Commit;
}
