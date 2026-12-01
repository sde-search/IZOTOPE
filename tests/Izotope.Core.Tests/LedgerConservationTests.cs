using System.Reflection;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Genesis;

namespace Izotope.Core.Tests;

public sealed class LedgerConservationTests
{
    [Fact]
    public void Overdraft_is_not_balanced()
    {
        var emitted = new UInt128(0, 10);
        var overdrawn = new PostedAmounts(CreditsPosted: emitted, DebitsPosted: emitted + UInt128.One);
        var empty = new PostedAmounts(UInt128.Zero, UInt128.Zero);

        Assert.False(LedgerConservation.IsPrecursorConserved(emitted, overdrawn, empty, empty));
        Assert.True(LedgerConservation.IsPrecursorConserved(
            emitted,
            new PostedAmounts(emitted, UInt128.Zero),
            empty,
            empty));
    }

    [Fact]
    public void Replay_allocates_once_then_skips_and_aborts_on_double_emission()
    {
        var budget = new UInt128(0, 1000);
        Assert.Equal(GenesisLedgerReplay.Decision.Allocate, GenesisLedgerReplay.Decide(UInt128.Zero, budget));
        Assert.Equal(GenesisLedgerReplay.Decision.Skip, GenesisLedgerReplay.Decide(budget, budget));
        Assert.Equal(GenesisLedgerReplay.Decision.Abort, GenesisLedgerReplay.Decide(budget + budget, budget));
    }

    [Fact]
    public void Starter_protium_is_included_when_no_entity_stores_it()
    {
        var config = GenesisConfig.Load(FindConfig());
        var generator = new WorldGenerator(config);
        var synthesize = typeof(WorldGenerator).GetMethod(
            "AmountToSynthesize",
            BindingFlags.Instance | BindingFlags.NonPublic);

        Assert.NotNull(synthesize);
        var amount = (UInt128)synthesize!.Invoke(generator, [SubstanceLedgers.Protium, UInt128.Zero])!;
        Assert.Equal(UInt128.Parse(config.StarterShipProtium), amount);
    }

    private static string FindConfig()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var path = Path.Combine(dir.FullName, "src", "Izotope.Genesis", "Data", "genesis_config.json");
            if (File.Exists(path)) return path;
            dir = dir.Parent;
        }

        throw new InvalidOperationException("genesis_config.json not found");
    }
}
