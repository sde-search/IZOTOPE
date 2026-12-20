using Izotope.Server.Features.WorldOverview;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Core.Tests;

public class WorldMapAuthTests
{
    [Fact]
    public async Task World_map_and_density_require_admin_key()
    {
        var previous = Environment.GetEnvironmentVariable(AdminKeyGuard.AdminKeyEnv);
        try
        {
            using var services = new ServiceCollection().BuildServiceProvider();

            Environment.SetEnvironmentVariable(AdminKeyGuard.AdminKeyEnv, null);
            Assert.Equal(503, await Status(WorldMapEndpoint.HandleAsync(new DefaultHttpContext(), services)));
            Assert.Equal(503, await Status(WorldMapDensityEndpoint.HandleAsync(new DefaultHttpContext(), services)));

            Environment.SetEnvironmentVariable(AdminKeyGuard.AdminKeyEnv, "secret");
            Assert.Equal(401, await Status(WorldMapEndpoint.HandleAsync(new DefaultHttpContext(), services)));
            Assert.Equal(401, await Status(WorldMapDensityEndpoint.HandleAsync(new DefaultHttpContext(), services)));

            var wrong = new DefaultHttpContext();
            wrong.Request.Headers["X-Admin-Key"] = "wrong";
            Assert.Equal(401, await Status(WorldMapEndpoint.HandleAsync(wrong, services)));
            Assert.Equal(401, await Status(WorldMapDensityEndpoint.HandleAsync(wrong, services)));

            var header = new DefaultHttpContext();
            header.Request.Headers["X-Admin-Key"] = "secret";
            Assert.Equal(200, await Status(WorldMapEndpoint.HandleAsync(header, services)));
            Assert.Equal(200, await Status(WorldMapDensityEndpoint.HandleAsync(header, services)));

            var bearer = new DefaultHttpContext();
            bearer.Request.Headers.Authorization = "Bearer secret";
            Assert.Equal(200, await Status(WorldMapEndpoint.HandleAsync(bearer, services)));
            Assert.Equal(200, await Status(WorldMapDensityEndpoint.HandleAsync(bearer, services)));
        }
        finally
        {
            Environment.SetEnvironmentVariable(AdminKeyGuard.AdminKeyEnv, previous);
        }
    }

    private static async Task<int> Status(Task<IResult> pending)
    {
        var result = await pending;
        return result is IStatusCodeHttpResult status ? status.StatusCode ?? 200 : 200;
    }
}
