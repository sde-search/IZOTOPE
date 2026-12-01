namespace Izotope.Server.Features.Auth;

/// <summary>
/// Ищет файл .api_key, который Genesis пишет в корень репозитория,
/// поднимаясь от каталога сервера к родителям.
/// </summary>
public static class DevKeyLocator
{
    public static string? Read(params string[] startPaths)
    {
        foreach (var start in startPaths)
        {
            if (string.IsNullOrWhiteSpace(start))
                continue;

            var dir = new DirectoryInfo(start);
            for (var depth = 0; depth < 8 && dir != null; depth++, dir = dir.Parent)
            {
                var path = Path.Combine(dir.FullName, ".api_key");
                if (!File.Exists(path))
                    continue;

                var key = File.ReadAllText(path).Trim();
                if (key.Length > 0)
                    return key;
            }
        }

        return null;
    }
}
