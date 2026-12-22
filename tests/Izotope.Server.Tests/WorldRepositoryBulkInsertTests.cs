using Izotope.Core.Constants;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Tests;

public sealed class WorldRepositoryBulkInsertTests
{
    [Fact]
    public async Task Bulk_insert_advances_next_entity_id_past_max_id()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var repo = new WorldRepository(test.ConnectionString);
        await repo.BulkInsertAsync(
        [
            new WorldEntityRecord
            {
                Id = 5000,
                TemplateName = EntityTemplates.Star,
                DisplayName = "S5000",
                X = 1,
                Y = 2,
            },
        ]);

        var allocated = await repo.AllocateEntityIdAsync();
        Assert.Equal(5001, allocated);
        Assert.True(allocated > 5000);
    }
}
