using System.Diagnostics;
using System.Text.Json;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Server.Services;

namespace Izotope.Server.Features.Admin;

/// <summary>
/// Управление окружениями test/prod: systemd-юниты, файлы релизов, настройки мира и
/// запуск фоновой пересборки через izotope-world-regen@.service.
/// </summary>
public sealed class AdminControlService
{
    private static readonly (string Env, string ServerUnit, int ServerPort, string CtorUnit, int CtorPort)[] Envs =
    [
        ("test", "izotope-test-server", 7778, "izotope-test-constructors", 5181),
        ("prod", "izotope-prod-server", 7777, "izotope-prod-constructors", 5180),
    ];

    private readonly WorldSettingsStore _store;
    private readonly NotificationSettingsStore _notificationStore;

    public AdminControlService(
        WorldSettingsStore? store = null,
        NotificationSettingsStore? notificationStore = null)
    {
        _store = store ?? new WorldSettingsStore();
        _notificationStore = notificationStore ?? new NotificationSettingsStore();
    }

    public async Task<object> GetOverviewAsync(CancellationToken ct = default)
    {
        var envs = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var env in Envs)
        {
            var baseDir = _store.BaseDir(env.Env);
            var settings = _store.Load(env.Env);
            var regenState = await UnitStateAsync($"izotope-world-regen@{env.Env}.service", ct);
            var serverInfo = await UnitInfoAsync(env.ServerUnit, ct);
            var ctorInfo = await UnitInfoAsync(env.CtorUnit, ct);
            var serverVersion = await VersionAsync(env.ServerPort, ct);
            var ctorVersion = await VersionAsync(env.CtorPort, ct);
            var job = ReadJob(env.Env);
            DateTimeOffset? rebuiltAt = null;
            long? sinceRebuildSeconds = null;
            if (job is JsonElement jobElement
                && jobElement.TryGetProperty("state", out var jobState)
                && jobState.GetString() == "success"
                && jobElement.TryGetProperty("finishedAt", out var finished)
                && DateTimeOffset.TryParse(finished.GetString(), out var finishedAt))
            {
                rebuiltAt = finishedAt;
                sinceRebuildSeconds = Math.Max(0, (long)(DateTimeOffset.UtcNow - finishedAt).TotalSeconds);
            }

            envs[env.Env] = new
            {
                name = env.Env,
                baseDir,
                server = new
                {
                    unit = env.ServerUnit,
                    port = env.ServerPort,
                    state = serverInfo.State,
                    version = serverVersion.Version,
                    commitShort = serverVersion.CommitShort,
                    startedAt = serverInfo.StartedAt?.ToString("O"),
                    uptimeSeconds = serverInfo.UptimeSeconds,
                },
                constructors = new
                {
                    unit = env.CtorUnit,
                    port = env.CtorPort,
                    state = ctorInfo.State,
                    version = ctorVersion.Version,
                    commitShort = ctorVersion.CommitShort,
                    startedAt = ctorInfo.StartedAt?.ToString("O"),
                    uptimeSeconds = ctorInfo.UptimeSeconds,
                },
                deployedSha = ReadTrimmed(Path.Combine(baseDir, "deployed.sha")),
                regenState,
                regenActive = regenState is "active" or "activating" or "reloading",
                worldRebuiltAt = rebuiltAt?.ToString("O"),
                sinceRebuildSeconds,
                settings,
                settingsErrors = settings.Validate(),
                job,
                notifications = new
                {
                    enabled = _notificationStore.Load(env.Env).Enabled,
                    fileExists = File.Exists(_notificationStore.SettingsPath(env.Env)),
                },
            };
        }

        return new
        {
            name = "IZOTOPE",
            version = AppVersion.Number,
            commit = AppVersion.Commit,
            commitShort = AppVersion.CommitShort,
            env = Environment.GetEnvironmentVariable("IZOTOPE_ENV") ?? "dev",
            deployRoot = _store.Root,
            environments = envs,
        };
    }

    public async Task<(bool Ok, bool Conflict, string Message)> SaveSettingsAsync(
        string env,
        WorldSettings settings,
        CancellationToken ct = default)
    {
        var target = FindEnv(env);
        if (target == null)
            return (false, false, "Неизвестное окружение. Допустимо: test, prod.");
        var errors = settings.Validate();
        if (errors.Count > 0)
            return (false, false, string.Join("; ", errors));
        if (await IsRegenActiveAsync(env, ct))
            return (false, true, "Пересборка мира уже выполняется — настройки пока не сохраняются.");
        _store.Save(env, settings);
        return (true, false, "Настройки сохранены.");
    }

    public (bool Ok, string Message) SaveNotifications(bool testEnabled, bool prodEnabled)
    {
        NotificationSettings previousTest;
        try
        {
            previousTest = _notificationStore.Load("test");
            _notificationStore.Save("test", new NotificationSettings { Enabled = testEnabled });
        }
        catch (Exception ex)
        {
            return (false, $"Не удалось сохранить настройки уведомлений test: {ex.Message}");
        }

        try
        {
            _notificationStore.Save("prod", new NotificationSettings { Enabled = prodEnabled });
        }
        catch (Exception ex)
        {
            try
            {
                _notificationStore.Save("test", previousTest);
            }
            catch (Exception)
            {
                // Восстановление — лучшая попытка; основную ошибку уже возвращаем.
            }
            return (false, $"Не удалось сохранить настройки уведомлений prod: {ex.Message}");
        }

        return (true, "Настройки уведомлений сохранены.");
    }

    public async Task<(bool Ok, string Message)> ControlServiceAsync(
        string env,
        string service,
        string action,
        CancellationToken ct = default)
    {
        var target = FindEnv(env);
        if (target == null)
            return (false, "Неизвестное окружение. Допустимо: test, prod.");
        if (action is not ("start" or "stop" or "restart"))
            return (false, "Неизвестное действие. Допустимо: start, stop, restart.");
        var unit = service switch
        {
            "server" => target.Value.ServerUnit,
            "constructors" => target.Value.CtorUnit,
            _ => null,
        };
        if (unit == null)
            return (false, "Неизвестный сервис. Допустимо: server, constructors.");

        var (code, output) = await RunAsync("/usr/bin/systemctl", ["--no-block", action, unit], ct);
        return code == 0
            ? (true, $"systemctl {action} {unit}: выполнено")
            : (false, $"systemctl {action} {unit}: код {code}. {output}".Trim());
    }

    public async Task<(bool Ok, string Message)> StartRegenerationAsync(
        string env,
        WorldSettings? settings,
        CancellationToken ct = default)
    {
        var target = FindEnv(env);
        if (target == null)
            return (false, "Неизвестное окружение. Допустимо: test, prod.");
        var unit = $"izotope-world-regen@{env}.service";
        if (await IsRegenActiveAsync(env, ct))
            return (false, "Пересборка мира уже выполняется.");

        if (settings != null)
        {
            var errors = settings.Validate();
            if (errors.Count > 0)
                return (false, string.Join("; ", errors));
            _store.Save(env, settings);
        }

        WriteJob(env, "queued", "queued", "Пересборка мира поставлена в очередь.");
        var (code, output) = await RunAsync("/usr/bin/systemctl", ["--no-block", "start", unit], ct);
        if (code == 0)
            return (true, "Пересборка мира запущена. Следите за статусом на странице.");
        WriteJob(env, "failed", "start-failed", $"Не удалось запустить {unit}: код {code}.");
        return (false, $"Не удалось запустить {unit}: код {code}. {output}".Trim());
    }

    private void WriteJob(string env, string state, string step, string message)
    {
        try
        {
            var baseDir = _store.BaseDir(env);
            Directory.CreateDirectory(baseDir);
            var now = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
            var payload = new
            {
                state,
                step,
                message,
                startedAt = now,
                finishedAt = state is "queued" or "running" ? null : now,
            };
            File.WriteAllText(
                Path.Combine(baseDir, "admin_job.json"),
                JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception)
        {
            // Статус задачи не должен ломать запуск пересборки.
        }
    }

    private async Task<bool> IsRegenActiveAsync(string env, CancellationToken ct)
    {
        var state = await UnitStateAsync($"izotope-world-regen@{env}.service", ct);
        return state is "active" or "activating" or "reloading";
    }

    private static (string Env, string ServerUnit, int ServerPort, string CtorUnit, int CtorPort)? FindEnv(string env) =>
        Envs.Select(item => (ValueTuple<string, string, int, string, int>?)item)
            .FirstOrDefault(item => string.Equals(item?.Item1, env, StringComparison.Ordinal));

    private static async Task<string> UnitStateAsync(string unit, CancellationToken ct)
    {
        var (_, output) = await RunAsync("/usr/bin/systemctl", ["is-active", unit], ct);
        var state = output.Trim();
        return string.IsNullOrWhiteSpace(state) ? "inactive" : state;
    }

    private sealed record UnitInfo(string State, DateTimeOffset? StartedAt, long? UptimeSeconds);

    private static async Task<UnitInfo> UnitInfoAsync(string unit, CancellationToken ct)
    {
        var state = await UnitStateAsync(unit, ct);
        DateTimeOffset? startedAt = null;
        long? uptime = null;
        if (state is "active" or "activating")
        {
            var (_, output) = await RunAsync(
                "/usr/bin/systemctl",
                ["show", unit, "-p", "ActiveEnterTimestamp", "--timestamp=unix", "--value"],
                ct);
            var raw = output.Trim();
            if (raw.StartsWith('@')
                && long.TryParse(raw[1..], out var unixSeconds)
                && unixSeconds > 0)
            {
                startedAt = DateTimeOffset.FromUnixTimeSeconds(unixSeconds).ToUniversalTime();
                uptime = Math.Max(0, (long)(DateTimeOffset.UtcNow - startedAt.Value).TotalSeconds);
            }
        }

        return new UnitInfo(state, startedAt, uptime);
    }

    private static async Task<(string? Version, string? CommitShort)> VersionAsync(int port, CancellationToken ct)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromMilliseconds(900) };
            var json = await http.GetStringAsync($"http://127.0.0.1:{port}/api/version", ct);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var version = root.TryGetProperty("version", out var versionProp) ? versionProp.GetString() : null;
            string? commitShort = null;
            if (root.TryGetProperty("commitShort", out var shortProp) && shortProp.ValueKind == JsonValueKind.String)
                commitShort = shortProp.GetString();
            if (string.IsNullOrWhiteSpace(commitShort)
                && root.TryGetProperty("commit", out var commitProp)
                && commitProp.ValueKind == JsonValueKind.String)
            {
                var commit = commitProp.GetString() ?? string.Empty;
                if (commit.Length > 7) commitShort = commit[..7];
                else if (commit.Length > 0) commitShort = commit;
            }
            return (version, string.IsNullOrWhiteSpace(commitShort) ? null : commitShort);
        }
        catch (Exception)
        {
            return (null, null);
        }
    }

    private static async Task<(int Code, string Output)> RunAsync(
        string file,
        IReadOnlyList<string> args,
        CancellationToken ct)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = file,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            foreach (var arg in args)
                psi.ArgumentList.Add(arg);

            using var process = Process.Start(psi);
            if (process == null)
                return (1, "не удалось запустить процесс");
            var stdout = await process.StandardOutput.ReadToEndAsync(ct);
            var stderr = await process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);
            var text = string.Join(" ", new[] { stdout.Trim(), stderr.Trim() }
                .Where(value => value.Length > 0));
            return (process.ExitCode, text);
        }
        catch (Exception ex)
        {
            return (1, ex.Message);
        }
    }

    private static string? ReadTrimmed(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private JsonElement? ReadJob(string env)
    {
        try
        {
            var path = Path.Combine(_store.BaseDir(env), "admin_job.json");
            if (!File.Exists(path))
                return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            return doc.RootElement.Clone();
        }
        catch (Exception)
        {
            return null;
        }
    }
}
