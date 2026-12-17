using System.Text.Json;
using Izotope.Core.Simulation;

namespace Izotope.Server.Features.Admin;

/// <summary>
/// Хранит настройки пересборки мира в /opt/izotope/&lt;env&gt;/world_settings.json.
/// Файл переживает деплои и читается Genesis при пересборке.
/// </summary>
public sealed class WorldSettingsStore
{
    public const string RootEnv = "IZOTOPE_DEPLOY_ROOT";
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    private readonly string _root;

    public WorldSettingsStore(string? root = null)
    {
        _root = string.IsNullOrWhiteSpace(root)
            ? Environment.GetEnvironmentVariable(RootEnv) ?? "/opt/izotope"
            : root;
    }

    public string Root => _root;

    public string BaseDir(string env)
    {
        if (env is not ("test" or "prod"))
            throw new ArgumentException("Окружение должно быть test или prod.", nameof(env));
        return Path.Combine(_root, env);
    }

    public string SettingsPath(string env) => Path.Combine(BaseDir(env), "world_settings.json");

    public WorldSettings Load(string env)
    {
        var path = SettingsPath(env);
        if (!File.Exists(path))
            return WorldSettings.Default;
        try
        {
            var settings = JsonSerializer.Deserialize<WorldSettings>(File.ReadAllText(path), Json);
            return settings ?? WorldSettings.Default;
        }
        catch (Exception)
        {
            return WorldSettings.Default;
        }
    }

    public WorldSettings Save(string env, WorldSettings settings)
    {
        var errors = settings.Validate();
        if (errors.Count > 0)
            throw new ArgumentException(string.Join("; ", errors));

        var dir = BaseDir(env);
        Directory.CreateDirectory(dir);
        var path = SettingsPath(env);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(settings, Json));
        File.Move(tmp, path, overwrite: true);
        return settings;
    }
}
