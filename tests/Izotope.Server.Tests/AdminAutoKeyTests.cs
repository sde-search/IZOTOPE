using Izotope.Server.Features.Admin;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Http;

namespace Izotope.Server.Tests;

public class AdminAutoKeyTests
{
    [Fact]
    public void Auto_key_is_404_on_game_server_and_ok_on_constructors()
    {
        var previous = Environment.GetEnvironmentVariable(AdminKeyGuard.AdminKeyEnv);
        try
        {
            Environment.SetEnvironmentVariable(AdminKeyGuard.AdminKeyEnv, "secret");
            var denied = AdminEndpoint.AutoKey(allowAutoKey: false);
            Assert.Equal(404, Assert.IsAssignableFrom<IStatusCodeHttpResult>(denied).StatusCode);

            var allowed = AdminEndpoint.AutoKey(allowAutoKey: true);
            Assert.Equal(200, Assert.IsAssignableFrom<IStatusCodeHttpResult>(allowed).StatusCode ?? 200);

            Environment.SetEnvironmentVariable(AdminKeyGuard.AdminKeyEnv, null);
            var missing = AdminEndpoint.AutoKey(allowAutoKey: true);
            Assert.Equal(503, Assert.IsAssignableFrom<IStatusCodeHttpResult>(missing).StatusCode);
        }
        finally
        {
            Environment.SetEnvironmentVariable(AdminKeyGuard.AdminKeyEnv, previous);
        }
    }
}
