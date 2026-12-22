using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Genesis;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Tests;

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
    public void Starter_protium_is_included_in_the_ship_composition()
    {
        var config = GenesisConfig.Load(FindConfig());
        var ship = new WorldEntityRecord
        {
            Id = 1001,
            TemplateName = EntityTemplates.PlayerShip,
            DisplayName = "SHP-1",
            X = 0,
            Y = 0,
        };

        var compositions = GenesisComposition.Build(config, [ship]);
        var composition = compositions[1001];

        Assert.Equal(UInt128.Parse(config.StarterShipProtium),
            composition[SubstanceLedgers.Protium]);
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
