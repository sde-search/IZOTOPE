using Izotope.Core.Simulation;
using Izotope.Server.Features.Admin;

namespace Izotope.Server.Tests;

public sealed class AdminSettingsTests
{
    [Fact]
    public void World_settings_store_round_trips_test_and_prod_separately()
    {
        var root = Path.Combine(Path.GetTempPath(), "izotope-admin-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new WorldSettingsStore(root);
            Assert.Equal(40, store.Load("test").Stars);

            var testSettings = new WorldSettings { Stars = 12, Planets = 34, Seed = 7, StarMass = "100", PlanetMass = "200", StarterProtium = "300" };
            store.Save("test", testSettings);
            store.Save("prod", new WorldSettings { Stars = 2, Planets = 3, Seed = 8, StarMass = "100", PlanetMass = "200", StarterProtium = "300" });

            var loadedTest = store.Load("test");
            Assert.Equal(12, loadedTest.Stars);
            Assert.Equal(34, loadedTest.Planets);
            Assert.Equal(7, loadedTest.Seed);
            Assert.Equal("100", loadedTest.StarMass);
            Assert.Equal("300", loadedTest.StarterProtium);

            var loadedProd = store.Load("prod");
            Assert.Equal(2, loadedProd.Stars);
            Assert.Equal(3, loadedProd.Planets);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void World_settings_store_rejects_unknown_environment_and_invalid_values()
    {
        var root = Path.Combine(Path.GetTempPath(), "izotope-admin-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new WorldSettingsStore(root);
            Assert.Throws<ArgumentException>(() => store.Load("staging"));
            Assert.Throws<ArgumentException>(() =>
                store.Save("test", new WorldSettings { Stars = 0 }));
            Assert.False(File.Exists(store.SettingsPath("test")));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
