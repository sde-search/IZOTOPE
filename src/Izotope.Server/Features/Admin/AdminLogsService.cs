using System.Diagnostics;
using System.Text;

namespace Izotope.Server.Features.Admin;

/// <summary>
/// Чтение операционных логов test/prod: journald для systemd-юнитов и
/// хвост файлов admin_regen.log/admin_job.json. Whitelist источников — в коде.
/// </summary>
public sealed class AdminLogsService
{
    public const int DefaultLines = 200;
    public const int MinLines = 1;
    public const int MaxLines = 2000;

    private const int MaxTailBytes = 2 * 1024 * 1024;
    private static readonly TimeSpan JournalTimeout = TimeSpan.FromSeconds(8);
    private static readonly string[] HintPrefixes =
    [
        "Hint: You are currently not seeing messages from other users and the system.",
        "Users in groups 'adm', 'systemd-journal' can see all messages.",
        "Pass -q to turn off this notice.",
    ];

    private readonly record struct SourceDef(
        string Id,
        string Title,
        string Kind,
        string Env,
        string? Unit,
        string? RelativePath);

    private static readonly SourceDef[] Defs =
    [
        new("test-server", "TEST · игровой сервер (journald)", "journal", "test", "izotope-test-server", null),
        new("prod-server", "PROD · игровой сервер (journald)", "journal", "prod", "izotope-prod-server", null),
        new("test-constructors", "TEST · конструктор (journald)", "journal", "test", "izotope-test-constructors", null),
        new("prod-constructors", "PROD · конструктор (journald)", "journal", "prod", "izotope-prod-constructors", null),
        new("runner", "CI/CD runner (journald)", "journal", "common", "izotope-act-runner", null),
        new("test-regen", "TEST · пересборка мира (journald)", "journal", "test", "izotope-world-regen@test.service", null),
        new("prod-regen", "PROD · пересборка мира (journald)", "journal", "prod", "izotope-world-regen@prod.service", null),
        new("test-admin-regen-log", "TEST · admin_regen.log", "file", "test", null, "test/admin_regen.log"),
        new("prod-admin-regen-log", "PROD · admin_regen.log", "file", "prod", null, "prod/admin_regen.log"),
        new("test-admin-job", "TEST · admin_job.json", "file", "test", null, "test/admin_job.json"),
        new("prod-admin-job", "PROD · admin_job.json", "file", "prod", null, "prod/admin_job.json"),
    ];

    private readonly Func<string, IReadOnlyList<string>, CancellationToken, Task<JournalRunResult>> _journalRunner;
    private readonly string _baseDir;

    public AdminLogsService(
        Func<string, IReadOnlyList<string>, CancellationToken, Task<JournalRunResult>>? journalRunner = null,
        string? baseDir = null)
    {
        _journalRunner = journalRunner ?? RunJournalAsync;
        _baseDir = string.IsNullOrWhiteSpace(baseDir) ? "/opt/izotope" : baseDir;
    }

    private string? FilePathFor(SourceDef def)
    {
        return string.IsNullOrEmpty(def.RelativePath)
            ? null
            : Path.Combine(_baseDir, def.RelativePath);
    }

    public IReadOnlyList<AdminLogSource> GetSources()
    {
        return Defs.Select(ToPublic).ToList();
    }

    public AdminLogSource? FindSource(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return null;
        var def = Defs.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.Ordinal));
        return def.Id == null ? null : ToPublic(def);
    }

    public bool TryValidateRequest(string? source, string? rawLines, out int lines, out string? error)
    {
        lines = DefaultLines;
        error = null;
        if (FindSource(source) == null)
        {
            error = "Неизвестный источник логов.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(rawLines))
            return true;
        if (!int.TryParse(rawLines.Trim(), out var parsed))
        {
            error = $"Число строк должно быть целым от {MinLines} до {MaxLines}.";
            return false;
        }
        lines = ClampLines(parsed);
        return true;
    }

    public static int ClampLines(int requested)
    {
        if (requested < MinLines) return MinLines;
        if (requested > MaxLines) return MaxLines;
        return requested;
    }

    public async Task<AdminLogsReadResult> ReadAsync(string sourceId, int lines, CancellationToken ct = default)
    {
        var def = Defs.FirstOrDefault(item => string.Equals(item.Id, sourceId, StringComparison.Ordinal));
        if (def.Id == null)
            return new AdminLogsReadResult(sourceId ?? string.Empty, "Неизвестный источник", [], 0,
                ClampLines(lines), false, "Неизвестный источник логов.");

        var limit = ClampLines(lines);
        try
        {
            return def.Kind == "journal"
                ? await ReadJournalAsync(def, limit, ct)
                : await ReadFileAsync(def, limit, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new AdminLogsReadResult(def.Id, def.Title, [], 0, limit, false, ex.Message);
        }
    }

    private AdminLogSource ToPublic(SourceDef def)
    {
        var path = FilePathFor(def);
        var exists = def.Kind == "file" && path != null ? File.Exists(path) : true;
        return new AdminLogSource(def.Id, def.Title, def.Kind, def.Env, def.Unit, exists);
    }

    private async Task<AdminLogsReadResult> ReadJournalAsync(SourceDef def, int limit, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(def.Unit))
            return new AdminLogsReadResult(def.Id, def.Title, [], 0, limit, false, "У источника не задан systemd-юнит.");

        var args = new List<string>
        {
            "-q",
            "-u", def.Unit,
            "-n", limit.ToString(),
            "--no-pager",
            "-o", "short-iso",
        };
        var run = await _journalRunner("/usr/bin/journalctl", args, ct);
        var stdoutLines = SplitLines(run.StdOut);
        var relevantOut = stdoutLines.Where(line => !IsHintLine(line)).ToList();

        if (run.ExitCode != 0)
        {
            var errLines = SplitLines(run.StdErr).Where(line => !IsHintLine(line)).ToList();
            var message = errLines.Count > 0
                ? string.Join(" ", errLines)
                : relevantOut.Count > 0 ? string.Join(" ", relevantOut.Take(3)) : "journalctl завершился с ошибкой.";
            message = message.Trim();
            if (message.Length > 500) message = message[..500];
            return new AdminLogsReadResult(def.Id, def.Title, [], 0, limit, false,
                $"Не удалось прочитать journald для {def.Unit} (код {run.ExitCode}): {message}");
        }

        var truncated = relevantOut.Count > limit;
        var trimmed = truncated ? relevantOut.Skip(relevantOut.Count - limit).ToList() : relevantOut;
        return new AdminLogsReadResult(def.Id, def.Title, trimmed, trimmed.Count, limit, truncated, null);
    }

    private async Task<AdminLogsReadResult> ReadFileAsync(SourceDef def, int limit, CancellationToken ct)
    {
        var path = FilePathFor(def);
        if (string.IsNullOrEmpty(path) || !File.Exists(path))
            return new AdminLogsReadResult(def.Id, def.Title, [], 0, limit, false,
                $"Файл не найден: {path ?? "путь не задан"}");

        var (text, truncatedFile) = await ReadTailTextAsync(path, MaxTailBytes, ct);
        var all = SplitLines(text);
        var truncated = truncatedFile || all.Count > limit;
        var result = all.Count > limit ? all.Skip(all.Count - limit).ToList() : all;
        return new AdminLogsReadResult(def.Id, def.Title, result, result.Count, limit, truncated, null);
    }

    private static async Task<(string Text, bool Truncated)> ReadTailTextAsync(
        string path, int maxBytes, CancellationToken ct)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete,
            bufferSize: 8192,
            useAsync: true);

        var length = stream.Length;
        var start = Math.Max(0, length - maxBytes);
        var truncated = start > 0;
        stream.Seek(start, SeekOrigin.Begin);
        var buffer = new byte[length - start];
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(offset, buffer.Length - offset), ct);
            if (read <= 0) break;
            offset += read;
        }

        var text = Encoding.UTF8.GetString(buffer, 0, offset);
        if (truncated)
        {
            // Первая строка может быть обрезана посреди UTF-8/строки — отбрасываем её.
            var newline = text.IndexOf('\n');
            text = newline >= 0 ? text[(newline + 1)..] : string.Empty;
        }
        return (text, truncated);
    }

    private static List<string> SplitLines(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return [];
        var normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
        var lines = normalized.Split('\n').ToList();
        while (lines.Count > 0 && lines[^1].Length == 0)
            lines.RemoveAt(lines.Count - 1);
        return lines;
    }

    private static bool IsHintLine(string line)
    {
        var trimmed = line.Trim();
        if (trimmed.Length == 0) return false;
        if (trimmed == "-- No entries --") return true;
        foreach (var prefix in HintPrefixes)
        {
            if (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static async Task<JournalRunResult> RunJournalAsync(
        string file,
        IReadOnlyList<string> args,
        CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(JournalTimeout);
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
                return new JournalRunResult(1, string.Empty, "не удалось запустить journalctl");

            var stdoutTask = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderrTask = process.StandardError.ReadToEndAsync(timeout.Token);
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch (Exception) { }
                if (ct.IsCancellationRequested) throw;
                return new JournalRunResult(124, string.Empty, "таймаут чтения journald");
            }

            var stdout = await stdoutTask;
            var stderr = await stderrTask;
            return new JournalRunResult(process.ExitCode, stdout, stderr);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new JournalRunResult(1, string.Empty, ex.Message);
        }
    }
}
