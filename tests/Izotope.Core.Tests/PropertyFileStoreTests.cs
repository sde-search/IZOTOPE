using Izotope.Core.Blueprints;
using Izotope.Server.Features.Properties.Consumers;
using Izotope.Server.Services;

namespace Izotope.Core.Tests;

public class PropertyFileStoreTests
{
    [Fact]
    public void Seed_examples_keeps_existing_and_is_idempotent()
    {
        var path = TempPath();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path,
                """
                [{"id":"speed","title":"Своя скорость","reader":"Speed","substances":[101]}]
                """);

            var store = new PropertyFileStore(path);
            Assert.Equal("speed", store.Catalog()["speed"].Reader);

            Assert.Equal(3, store.SeedExamples());
            Assert.Equal("Своя скорость", store.Catalog()["speed"].Title);
            Assert.Equal(0, store.SeedExamples());
            Assert.Equal(4, store.Catalog().Count);

            Assert.Equal(4, store.ClearAll());
            Assert.Empty(store.Catalog());
        }
        finally
        {
            Cleanup(path);
        }
    }

    [Fact]
    public void Registry_evaluates_known_key_and_returns_null_for_unknown()
    {
        var registry = new PropertyConsumers([new SpeedConsumer()]);
        var channel = new PropertyChannel(new UInt128(0, 300), new UInt128(0, 1000), 300);

        Assert.Equal(12, registry.Evaluate("speed", channel));
        Assert.Equal(12, registry.Evaluate(" Speed ", channel));
        Assert.Null(registry.Evaluate("my_key", channel));
    }

    private static string TempPath() =>
        Path.Combine(Path.GetTempPath(), "izotope-props-" + Guid.NewGuid().ToString("N"), "game_properties.json");

    private static void Cleanup(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (dir != null && Directory.Exists(dir))
            Directory.Delete(dir, recursive: true);
    }
}
