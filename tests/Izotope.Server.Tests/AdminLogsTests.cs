using Izotope.Server.Features.Admin;
using Microsoft.AspNetCore.Http;

namespace Izotope.Server.Tests;

public sealed class AdminLogsTests
{
    private static readonly string[] ExpectedSources =
    [
        "test-server", "prod-server", "test-constructors", "prod-constructors", "runner",
        "test-regen", "prod-regen", "test-admin-regen-log", "prod-admin-regen-log",
        "test-admin-job", "prod-admin-job",
    ];

    [Fact]
    public void Sources_are_fixed_whitelist_and_unknown_ids_are_rejected()
    {
        var root = TempRoot();
        try
        {
            var service = new AdminLogsService(baseDir: root);
            var sources = service.GetSources();
            Assert.Equal(ExpectedSources.OrderBy(x => x), sources.Select(s => s.Id).OrderBy(x => x));
            Assert.Contains(sources, s => s.Id == "test-server" && s.Kind == "journal" && s.Unit == "izotope-test-server");
            Assert.Contains(sources, s => s.Id == "test-admin-job" && s.Kind == "file" && !s.Exists);
            Assert.Null(service.FindSource("scanner"));
            Assert.Null(service.FindSource("../test/admin_job.json"));
            Assert.Null(service.FindSource("izotope-test-server"));
            Assert.NotNull(service.FindSource("prod-admin-job"));
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public void Request_validation_clamps_lines_and_rejects_unknown_source()
    {
        var root = TempRoot();
        var service = new AdminLogsService(baseDir: root);
        try
        {
            Assert.True(service.TryValidateRequest("test-server", null, out var lines, out var error));
            Assert.Equal(AdminLogsService.DefaultLines, lines);
            Assert.Null(error);

            Assert.True(service.TryValidateRequest("test-server", "9999", out lines, out error));
            Assert.Equal(AdminLogsService.MaxLines, lines);

            Assert.True(service.TryValidateRequest("test-server", "0", out lines, out error));
            Assert.Equal(AdminLogsService.MinLines, lines);

            Assert.False(service.TryValidateRequest("test-server", "abc", out _, out error));
            Assert.NotNull(error);

            Assert.False(service.TryValidateRequest("unknown-source", "100", out _, out error));
            Assert.NotNull(error);
            Assert.False(service.TryValidateRequest(null, "100", out _, out error));
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public async Task File_source_returns_last_lines_and_missing_file_is_an_error_not_exception()
    {
        var root = TempRoot();
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "test"));
            await File.WriteAllLinesAsync(Path.Combine(root, "test", "admin_regen.log"),
                ["line-1", "line-2", "line-3", "line-4", "line-5"]);

            var service = new AdminLogsService(baseDir: root);
            Assert.True(service.GetSources().Single(s => s.Id == "test-admin-regen-log").Exists);

            var result = await service.ReadAsync("test-admin-regen-log", 2);
            Assert.Null(result.Error);
            Assert.Equal(["line-4", "line-5"], result.Lines);
            Assert.Equal(2, result.Count);
            Assert.True(result.Truncated);

            var missing = await service.ReadAsync("prod-admin-regen-log", 100);
            Assert.NotNull(missing.Error);
            Assert.Contains("не найден", missing.Error);
            Assert.Empty(missing.Lines);
            Assert.Equal(0, missing.Count);
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public async Task Journal_source_uses_whitelisted_unit_and_filters_hint_lines()
    {
        var root = TempRoot();
        try
        {
            string? capturedFile = null;
            IReadOnlyList<string>? capturedArgs = null;
            var service = new AdminLogsService(
                (file, args, _) =>
                {
                    capturedFile = file;
                    capturedArgs = args;
                    return Task.FromResult(new JournalRunResult(0,
                        "Hint: You are currently not seeing messages from other users and the system.\n" +
                        "Users in groups 'adm', 'systemd-journal' can see all messages.\n" +
                        "Pass -q to turn off this notice.\n" +
                        "2026-12-17T10:00:00+0000 host unit[1]: a\n" +
                        "2026-12-17T10:01:00+0000 host unit[1]: b\n" +
                        "2026-12-17T10:02:00+0000 host unit[1]: c\n",
                        string.Empty));
                },
                root);

            var result = await service.ReadAsync("test-server", 2);
            Assert.Null(result.Error);
            Assert.Equal(2, result.Count);
            Assert.True(result.Truncated);
            Assert.Equal(2, result.Lines.Count);
            Assert.DoesNotContain(result.Lines, l => l.StartsWith("Hint:", StringComparison.Ordinal));
            Assert.EndsWith(": b", result.Lines[0]);
            Assert.EndsWith(": c", result.Lines[1]);
            Assert.Equal("/usr/bin/journalctl", capturedFile);
            Assert.NotNull(capturedArgs);
            Assert.Contains("-q", capturedArgs);
            Assert.Contains("-u", capturedArgs);
            Assert.Contains("izotope-test-server", capturedArgs);
            Assert.Contains("-n", capturedArgs);
            Assert.Contains("2", capturedArgs);
            Assert.Contains("--no-pager", capturedArgs);
            Assert.Contains("short-iso", capturedArgs);
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public async Task Journal_failure_returns_readable_error()
    {
        var root = TempRoot();
        try
        {
            var service = new AdminLogsService(
                (_, _, _) => Task.FromResult(new JournalRunResult(1, string.Empty, "Failed to get journal: permission denied")),
                root);
            var result = await service.ReadAsync("prod-server", 100);
            Assert.NotNull(result.Error);
            Assert.Contains("izotope-prod-server", result.Error);
            Assert.Contains("permission denied", result.Error);
            Assert.Empty(result.Lines);
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public void Authorization_returns_401_without_key_and_503_without_configured_key()
    {
        var ctx = new DefaultHttpContext();
        Assert.Equal(503, StatusOf(AdminEndpoint.AuthorizeWithKey(ctx.Request, null)!));
        Assert.Equal(503, StatusOf(AdminEndpoint.AuthorizeWithKey(ctx.Request, "  ")!));

        Assert.Equal(401, StatusOf(AdminEndpoint.AuthorizeWithKey(ctx.Request, "secret")!));

        ctx.Request.Headers["X-Admin-Key"] = "wrong";
        Assert.Equal(401, StatusOf(AdminEndpoint.AuthorizeWithKey(ctx.Request, "secret")!));

        ctx.Request.Headers["X-Admin-Key"] = "secret-long";
        Assert.Equal(401, StatusOf(AdminEndpoint.AuthorizeWithKey(ctx.Request, "secret")!));

        ctx.Request.Headers["X-Admin-Key"] = "sec";
        Assert.Equal(401, StatusOf(AdminEndpoint.AuthorizeWithKey(ctx.Request, "secret")!));

        ctx.Request.Headers["X-Admin-Key"] = "secret";
        Assert.Null(AdminEndpoint.AuthorizeWithKey(ctx.Request, "secret"));

        var bearer = new DefaultHttpContext();
        bearer.Request.Headers.Authorization = "Bearer secret";
        Assert.Null(AdminEndpoint.AuthorizeWithKey(bearer.Request, "secret"));
    }

    private static int StatusOf(IResult result)
    {
        return result is IStatusCodeHttpResult status ? status.StatusCode ?? 0 : 0;
    }

    private static string TempRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "izotope-logs-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static void Cleanup(string? root)
    {
        if (!string.IsNullOrEmpty(root) && Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }
}
