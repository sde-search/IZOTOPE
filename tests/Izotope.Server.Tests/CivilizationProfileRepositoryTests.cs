using System.Text.Json;
using Izotope.Genesis;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Tests;

public sealed class CivilizationProfileRepositoryTests
{
    [Fact]
    public async Task Repository_saves_reads_upserts_and_clears_profiles()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        await new SchemaInitializer(test.ConnectionString).InitializeAsync();
        await new SchemaInitializer(test.ConnectionString).InitializeAsync();

        var repo = new CivilizationProfileRepository(test.ConnectionString);
        var space = new CivilizationProfileRecord
        {
            EntityId = 10,
            HostEntityId = 1,
            Kind = "space",
            Name = "Alpha Beta Gamma",
            PersonaText = "persona text",
            PersonaJson = """{"tone":"calm"}""",
            PromptVersion = 2,
            CreatedTurn = 3,
            OwnerPlayerId = 1001,
        };
        var planet = new CivilizationProfileRecord
        {
            EntityId = 20,
            HostEntityId = 1000,
            Kind = "planet",
            Name = "Delta Epsilon Zeta",
            PersonaText = null,
            PersonaJson = null,
            PromptVersion = 1,
            CreatedTurn = 0,
            OwnerPlayerId = null,
        };

        await repo.SaveBatchAsync([planet, space]);

        var all = await repo.GetAllAsync();
        Assert.Equal(2, all.Count);
        Assert.Equal(10, all[0].EntityId);
        Assert.Equal(1, all[0].HostEntityId);
        Assert.Equal("space", all[0].Kind);
        Assert.Equal("Alpha Beta Gamma", all[0].Name);
        Assert.Equal("persona text", all[0].PersonaText);
        using (var json = JsonDocument.Parse(all[0].PersonaJson!))
            Assert.Equal("calm", json.RootElement.GetProperty("tone").GetString());
        Assert.Equal(2, all[0].PromptVersion);
        Assert.Equal(3, all[0].CreatedTurn);
        Assert.Equal(1001, all[0].OwnerPlayerId);
        Assert.NotEqual(default, all[0].CreatedAt);

        Assert.Equal(20, all[1].EntityId);
        Assert.Equal(1000, all[1].HostEntityId);
        Assert.Equal("planet", all[1].Kind);
        Assert.Null(all[1].PersonaText);
        Assert.Null(all[1].PersonaJson);
        Assert.Equal(1, all[1].PromptVersion);
        Assert.Null(all[1].OwnerPlayerId);

        var byId = await repo.GetByEntityIdAsync(20);
        Assert.NotNull(byId);
        Assert.Equal("Delta Epsilon Zeta", byId!.Name);
        Assert.Null(await repo.GetByEntityIdAsync(999));

        var updated = new CivilizationProfileRecord
        {
            EntityId = 10,
            HostEntityId = 1,
            Kind = "space",
            Name = "Updated Name",
            PersonaText = "new persona",
            PersonaJson = """{"tone":"bold"}""",
            PromptVersion = 3,
            CreatedTurn = 3,
            OwnerPlayerId = 1001,
        };
        await repo.SaveBatchAsync([updated]);
        var afterUpsert = await repo.GetByEntityIdAsync(10);
        Assert.NotNull(afterUpsert);
        Assert.Equal("Updated Name", afterUpsert!.Name);
        Assert.Equal("new persona", afterUpsert.PersonaText);
        Assert.Equal(3, afterUpsert.PromptVersion);
        using (var json = JsonDocument.Parse(afterUpsert.PersonaJson!))
            Assert.Equal("bold", json.RootElement.GetProperty("tone").GetString());
        Assert.Equal(2, (await repo.GetAllAsync()).Count);

        await repo.ClearAllAsync();
        Assert.Empty(await repo.GetAllAsync());
    }

    [Fact]
    public async Task Genesis_reset_truncates_civilization_profiles()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var repo = new CivilizationProfileRepository(test.ConnectionString);
        await repo.SaveBatchAsync(
        [
            new CivilizationProfileRecord
            {
                EntityId = 10,
                HostEntityId = 1,
                Kind = "space",
                Name = "Alpha Beta Gamma",
            },
        ]);
        Assert.Single(await repo.GetAllAsync());

        await GenesisReset.RunAsync(test.ConnectionString);

        Assert.Empty(await repo.GetAllAsync());
    }
}
