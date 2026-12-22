using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Server.Features.Properties.Mechanics;
using Izotope.Server.Services;

namespace Izotope.Server.Tests;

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
    public void Catalog_rereads_file_changed_after_store_creation()
    {
        var path = TempPath();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path,
                """
                [{"id":"first","title":"Первое","substances":[101]}]
                """);

            var store = new PropertyFileStore(path);
            Assert.Single(store.Catalog());

            File.WriteAllText(path,
                """
                [
                  {"id":"first","title":"Первое","substances":[101]},
                  {"id":"second","title":"Второе","reader":"speed","substances":[101]}
                ]
                """);

            Assert.Equal(2, store.Catalog().Count);
            Assert.Equal("Второе", store.Catalog()["second"].Title);
        }
        finally
        {
            Cleanup(path);
        }
    }

    [Fact]
    public void Substances_read_numbers_and_strings_the_same_and_skip_garbage()
    {
        var path = TempPath();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path,
                """
                [
                  {"id":"numbers","title":"Числа","substances":[101,5]},
                  {"id":"strings","title":"Строки","substances":["101","5"]},
                  {"id":"garbage","title":"Мусор","substances":["", "abc", true, null, 7]}
                ]
                """);

            var store = new PropertyFileStore(path);

            Assert.Equal(store.Catalog()["numbers"].Substances, store.Catalog()["strings"].Substances);
            Assert.Equal(new[] { new LedgerId(101), new LedgerId(5) }, store.Catalog()["strings"].Substances);
            Assert.Equal(new[] { new LedgerId(7) }, store.Catalog()["garbage"].Substances);

            // Запись по-прежнему идёт строками: удаление переписывает файл целиком.
            Assert.True(store.Delete("garbage"));
            var written = File.ReadAllText(path);
            Assert.Contains("\"101\"", written, StringComparison.Ordinal);
            Assert.DoesNotContain("101,", written, StringComparison.Ordinal);
        }
        finally
        {
            Cleanup(path);
        }
    }

    [Fact]
    public void Params_round_trip_and_legacy_rows_are_empty()
    {
        var path = TempPath();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path,
                """
                [{"id":"legacy","title":"Старое","reader":"speed","substances":[101]}]
                """);

            var store = new PropertyFileStore(path);
            Assert.Empty(store.Catalog()["legacy"].Parameters);

            var saved = store.Add("Скорость 100", [new LedgerId(101)], "speed",
                new Dictionary<string, string> { ["base"] = "100" },
                "Описание механики");

            var reopened = new PropertyFileStore(path);
            Assert.Equal("100", reopened.Catalog()[saved.Id].Parameters["base"]);
            Assert.Equal("Описание механики", reopened.Catalog()[saved.Id].Description);
            Assert.Empty(store.Catalog()["legacy"].Description);
        }
        finally
        {
            Cleanup(path);
        }
    }

    [Fact]
    public void Automatable_round_trips_and_update_without_value_keeps_existing()
    {
        var path = TempPath();
        try
        {
            var store = new PropertyFileStore(path);
            var saved = store.Add(
                "Добыча T1", [new LedgerId(107)], "mining.t1",
                new Dictionary<string, string> { ["rate"] = "10" },
                "Описание", automatable: true);

            Assert.True(saved.Automatable);
            var reopened = new PropertyFileStore(path);
            Assert.True(reopened.Catalog()[saved.Id].Automatable);
            Assert.Contains("\"automatable\": true", File.ReadAllText(path), StringComparison.Ordinal);

            var kept = reopened.Update(saved.Id, "Добыча T1", [new LedgerId(107)], "mining.t1", null);
            Assert.True(kept!.Automatable);

            var disabled = reopened.Update(
                saved.Id, "Добыча T1", [new LedgerId(107)], "mining.t1", null, automatable: false);
            Assert.False(disabled!.Automatable);
            Assert.False(new PropertyFileStore(path).Catalog()[saved.Id].Automatable);
        }
        finally
        {
            Cleanup(path);
        }
    }

    [Fact]
    public void Legacy_rows_without_automatable_default_to_false()
    {
        var path = TempPath();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path,
                """
                [{"id":"mining","title":"Добыча","reader":"mining.t1","substances":[107]}]
                """);

            var store = new PropertyFileStore(path);
            Assert.False(store.Catalog()["mining"].Automatable);

            var property = new GameProperty { Id = "x", Title = "X", Automatable = true };
            Assert.True(property.With("X2", [new LedgerId(101)], "speed").Automatable);
            Assert.False(property.With("X2", [new LedgerId(101)], "speed", automatable: false).Automatable);
        }
        finally
        {
            Cleanup(path);
        }
    }

    [Fact]
    public void Update_without_params_keeps_existing()
    {
        var path = TempPath();
        try
        {
            var store = new PropertyFileStore(path);
            var property = store.Add("Скорость 100", [new LedgerId(101)], "speed",
                new Dictionary<string, string> { ["base"] = "100" });

            var updated = store.Update(property.Id, "Скорость 100", [new LedgerId(101)], "speed", null);

            Assert.NotNull(updated);
            Assert.Equal("100", updated!.Parameters["base"]);
        }
        finally
        {
            Cleanup(path);
        }
    }

    [Fact]
    public void Seed_examples_rejects_conflicting_channel_parameters()
    {
        var path = TempPath();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path,
                """
                [{"id":"prop_x","title":"Своя скорость","reader":"speed","params":{"base":"100"},"substances":[101]}]
                """);

            var store = new PropertyFileStore(path);

            Assert.Throws<InvalidOperationException>(() =>
                store.SeedExamples(new PropertyMechanics(new MechanicRegistry([new SpeedMechanic()]))));
        }
        finally
        {
            Cleanup(path);
        }
    }

    [Fact]
    public void Registry_evaluates_known_key_and_returns_null_for_unknown()
    {
        var registry = new PropertyMechanics(new MechanicRegistry([new SpeedMechanic()]));
        var context = new MechanicContext
        {
            Cells = [],
            TotalMass = new UInt128(0, 1000),
            Properties = [],
            Traits = MaterialTraitRegistry.Default,
            Channel = new PropertyChannel(new UInt128(0, 300), new UInt128(0, 1000), 300),
        };

        var speed = registry.Evaluate("speed", context);
        Assert.NotNull(speed);
        Assert.Equal(MechanicResultKind.Number, speed!.Value.Kind);
        Assert.Equal(12, speed.Value.Value);
        Assert.Equal(12, registry.Evaluate(" Speed ", context)!.Value.Value);
        Assert.Null(registry.Evaluate("my_key", context));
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
