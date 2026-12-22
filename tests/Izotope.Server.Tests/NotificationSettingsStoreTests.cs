using System.Net;
using Izotope.Server.Services;

namespace Izotope.Server.Tests;

public sealed class NotificationSettingsStoreTests
{
    private sealed class CapturingHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    private static string NewRoot() =>
        Path.Combine(Path.GetTempPath(), "izotope-notify-test-" + Guid.NewGuid().ToString("N"));

    private static void Cleanup(string root)
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }

    [Fact]
    public void Defaults_to_enabled_and_no_file()
    {
        var root = NewRoot();
        try
        {
            var store = new NotificationSettingsStore(root, "test");
            Assert.True(store.Load("test").Enabled);
            Assert.False(File.Exists(store.SettingsPath("test")));
            Assert.True(store.IsCurrentEnabled());
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public void Saves_and_loads_test_and_prod_separately()
    {
        var root = NewRoot();
        try
        {
            var store = new NotificationSettingsStore(root, "test");
            store.Save("test", new NotificationSettings { Enabled = false });
            store.Save("prod", new NotificationSettings { Enabled = true });

            Assert.False(store.Load("test").Enabled);
            Assert.True(store.Load("prod").Enabled);
            Assert.True(File.Exists(Path.Combine(root, "test", "notifications.json")));
            Assert.True(File.Exists(Path.Combine(root, "prod", "notifications.json")));
            Assert.EndsWith("notifications.json", store.SettingsPath("test"));
            Assert.Contains("\"enabled\"", File.ReadAllText(store.SettingsPath("test")));
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public void Rejects_unknown_environment()
    {
        var root = NewRoot();
        try
        {
            var store = new NotificationSettingsStore(root, "test");
            Assert.Throws<ArgumentException>(() => store.BaseDir("staging"));
            Assert.Throws<ArgumentException>(() => store.Load("staging"));
            Assert.Throws<ArgumentException>(() => store.Save("staging", new NotificationSettings()));
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public async Task Service_respects_env_file_without_restart()
    {
        var root = NewRoot();
        try
        {
            var store = new NotificationSettingsStore(root, "test");
            var handler = new CapturingHandler();
            using var service = new NtfyNotificationService(new NotificationOptions(), handler, store);

            store.Save("test", new NotificationSettings { Enabled = false });
            await service.NotifyAsync("выключено");
            Assert.Equal(0, handler.Calls);

            store.Save("test", new NotificationSettings { Enabled = true });
            await service.NotifyAsync("включено");
            Assert.Equal(1, handler.Calls);
        }
        finally
        {
            Cleanup(root);
        }
    }

    [Fact]
    public async Task Options_disabled_overrides_enabled_file()
    {
        var root = NewRoot();
        try
        {
            var store = new NotificationSettingsStore(root, "test");
            store.Save("test", new NotificationSettings { Enabled = true });
            var handler = new CapturingHandler();
            using var service = new NtfyNotificationService(new NotificationOptions { Enabled = false }, handler, store);

            await service.NotifyAsync("сообщение");

            Assert.Equal(0, handler.Calls);
        }
        finally
        {
            Cleanup(root);
        }
    }
}
