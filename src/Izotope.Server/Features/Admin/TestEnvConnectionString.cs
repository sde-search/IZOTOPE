namespace Izotope.Server.Features.Admin;

/// <summary>
/// Строка подключения к test-БД для админки на конструкторе (сама игра в DI не нужна).
/// </summary>
public static class TestEnvConnectionString
{
    public const string EnvVar = "IZOTOPE_TEST_CONNECTION_STRING";
    public const string DefaultEnvFile = "/etc/izotope/test.env";

    public static string? Resolve(string? envFilePath = null)
    {
        var fromEnv = Environment.GetEnvironmentVariable(EnvVar);
        if (!string.IsNullOrWhiteSpace(fromEnv))
            return fromEnv.Trim();

        var path = string.IsNullOrWhiteSpace(envFilePath) ? DefaultEnvFile : envFilePath;
        if (!File.Exists(path))
            return null;
        return FromFileContent(File.ReadAllText(path));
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
