namespace Izotope.Server.Features.Admin;

/// <summary>
/// Строка подключения к test-БД для админки на конструкторе (сама игра в DI не нужна).
/// </summary>
public static class TestEnvConnectionString
{
    public const string EnvVar = "IZOTOPE_TEST_CONNECTION_STRING";
    public const string DefaultEnvFile = "/etc/izotope/test.env";
    public const string FallbackEnvFile = "/opt/izotope/test/test-db.env";

    public static string? Resolve(string? envFilePath = null, IEnumerable<string>? fallbackPaths = null)
    {
        var fromEnv = Environment.GetEnvironmentVariable(EnvVar);
        if (!string.IsNullOrWhiteSpace(fromEnv))
            return fromEnv.Trim();

        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(envFilePath))
        {
            candidates.Add(envFilePath);
        }
        else
        {
            candidates.Add(DefaultEnvFile);
            candidates.Add(FallbackEnvFile);
        }

        if (fallbackPaths != null)
            candidates.AddRange(fallbackPaths);

        foreach (var path in candidates)
        {
            if (string.IsNullOrWhiteSpace(path))
                continue;
            if (TryReadFile(path, out var cs))
                return cs;
        }

        return null;
    }

    private static bool TryReadFile(string path, out string? connectionString)
    {
        connectionString = null;
        try
        {
            if (!File.Exists(path))
                return false;
            var value = FromFileContent(File.ReadAllText(path));
            if (string.IsNullOrWhiteSpace(value))
                return false;
            connectionString = value;
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException
            or IOException
            or ArgumentException
            or NotSupportedException)
        {
            // /etc/izotope/test.env — root 0600 и процессу pppo недоступен: идём к читаемому fallback.
            return false;
        }
    }

    public static string? FromFileContent(string content)
    {
        string? connectionStrings = null;
        string? izotope = null;
        foreach (var raw in content.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#') || !line.Contains('='))
                continue;
            var eq = line.IndexOf('=');
            var key = line[..eq].Trim();
            var value = Unquote(line[(eq + 1)..].Trim());
            if (key.Equals("ConnectionStrings__Izotope", StringComparison.Ordinal))
                connectionStrings = value;
            else if (key.Equals("IZOTOPE_CONNECTION_STRING", StringComparison.Ordinal))
                izotope = value;
        }

        if (!string.IsNullOrWhiteSpace(connectionStrings))
            return connectionStrings;
        return string.IsNullOrWhiteSpace(izotope) ? null : izotope;
    }

    private static string Unquote(string value)
    {
        if (value.Length >= 2 &&
            ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
            return value[1..^1];
        return value;
    }
}
