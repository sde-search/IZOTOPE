using Izotope.Server.DI;
using Izotope.Server.Features.Admin;
using Izotope.Server.Features.Fuel;
using Izotope.Server.Features.Mechanics.Craft;
using Izotope.Server.Features.Mechanics.Mining;
using Izotope.Server.Features.Properties;

namespace Izotope.Server.Tests;

public class EndpointMapperTests
{
    [Fact]
    public void Game_host_maps_mechanics_and_skips_nested_settings_and_admin()
    {
        var names = Names(EndpointHost.Game);

        Assert.Contains(nameof(CraftEndpoints.MapCraftEndpoints), names);
        Assert.Contains(nameof(FuelEndpoint.MapFuelEndpoints), names);
        Assert.Contains(nameof(MiningEndpoints.MapMiningEndpoints), names);
        Assert.DoesNotContain(nameof(MiningSettingsEndpoint.MapMiningSettingsEndpoints), names);
        Assert.DoesNotContain(nameof(AdminEndpoint.MapAdminEndpoints), names);
        Assert.Contains(nameof(PropertyEndpoint.MapPropertyEndpoints), names);
    }

    [Fact]
    public void Constructors_host_maps_lab_only()
    {
        var names = Names(EndpointHost.Constructors);

        Assert.Contains(nameof(PropertyEndpoint.MapPropertyEndpoints), names);
        Assert.Contains(nameof(VersionEndpoint.MapVersionEndpoints), names);
        Assert.DoesNotContain(nameof(FuelEndpoint.MapFuelEndpoints), names);
        Assert.DoesNotContain(nameof(CraftEndpoints.MapCraftEndpoints), names);
        Assert.DoesNotContain(nameof(AdminEndpoint.MapAdminEndpoints), names);
        Assert.DoesNotContain(nameof(MiningSettingsEndpoint.MapMiningSettingsEndpoints), names);
    }

    private static HashSet<string> Names(EndpointHost host) =>
        EndpointMapper.Discover(typeof(EndpointMapper).Assembly, host)
            .Select(method => method.Name)
            .ToHashSet(StringComparer.Ordinal);
}
