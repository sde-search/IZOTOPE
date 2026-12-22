using Izotope.Core.Constants;
using Izotope.Genesis;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Tests;

public sealed class GenesisResetTests
{
    [Fact]
    public async Task Reset_clears_player_discovered_entities_to_prevent_ghosts()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var discoveries = new PlayerDiscoveryRepository(test.ConnectionString);
        var codec = new GlyphCodec("genesis-reset-test-secret");
        await discoveries.UpsertAsync(
            1001,
            33786,
            EntityTemplates.Planet,
            codec.EncodeStable(100, 200),
            100,
            200,
            DateTimeOffset.UtcNow,
            CancellationToken.None);
        Assert.Single(await discoveries.GetForPlayerAsync(1001));

        await GenesisReset.RunAsync(test.ConnectionString);

        Assert.Empty(await discoveries.GetForPlayerAsync(1001));
    }
}
