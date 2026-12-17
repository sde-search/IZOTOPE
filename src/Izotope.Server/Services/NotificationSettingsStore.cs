using System.Text.Json;

namespace Izotope.Server.Services;

/// <summary>
/// Хранит переключатель уведомлений в /opt/izotope/&lt;env&gt;/notifications.json.
/// Нет файла или файл битый — уведомления включены.
/// </summary>
public sealed class NotificationSettingsStore
{
    public const string RootEnv = "IZOTOPE_DEPLOY_ROOT";
    public const string EnvEnv = "IZOTOPE_ENV";
    public const string FileName = "notifications.json";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    private readonly string _root;
    private readonly string _env;

    public NotificationSettingsStore(string? root = null, string? env = null)
    {
        _root = string.IsNullOrWhiteSpace(root)
            ? Environment.GetEnvironmentVariable(RootEnv) ?? "/opt/izotope"
            : root;
        _env = string.IsNullOrWhiteSpace(env)
            ? Environment.GetEnvironmentVariable(EnvEnv) ?? string.Empty
            : env.Trim();
    }

    public string Root => _root;
    public string Env => _env;

    public string BaseDir(string env)
    {
        if (env is not ("test" or "prod"))
            throw new ArgumentException("Окружение должно быть test или prod.", nameof(env));
        return Path.Combine(_root, env);
    }

    public string SettingsPath(string env) => Path.Combine(BaseDir(env), FileName);

    public NotificationSettings Load(string env)
    {
        var path = SettingsPath(env);
        if (!File.Exists(path))
            return new NotificationSettings();
        try
        {
            var settings = JsonSerializer.Deserialize<NotificationSettings>(File.ReadAllText(path), Json);
            return settings ?? new NotificationSettings();
        }
        catch (Exception)
        {
            return new NotificationSettings();
        }
    }

    public void Save(string env, NotificationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var dir = BaseDir(env);
        Directory.CreateDirectory(dir);
        var path = SettingsPath(env);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(settings, Json));
        File.Move(tmp, path, overwrite: true);
    }

    public bool IsCurrentEnabled()
    {
        if (_env is not ("test" or "prod"))
            return true;
        return Load(_env).Enabled;
    }
}
