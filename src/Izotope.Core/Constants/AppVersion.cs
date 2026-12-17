using System.Reflection;

namespace Izotope.Core.Constants;

/// <summary>
/// Единая версия приложения. Источник — Directory.Build.props (InformationalVersion).
/// </summary>
public static class AppVersion
{
    public static string Number =>
        typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion?.Split('+')[0] ?? "1";
}
