using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.TigerBeetle;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Служебный реестр: сколько каждого из 17 веществ создано.
/// Не часть мостика.
/// </summary>
public static class SubstanceLedgerEndpoint
{
    public static IEndpointRouteBuilder MapSubstanceLedger(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/world/substances", async (IServiceProvider services) =>
        {
            var ledger = services.GetService<TigerBeetleLedgerService>();
            if (ledger == null)
                return Results.Ok(Array.Empty<SubstanceLedgerRowDto>());

            var rows = new List<SubstanceLedgerRowDto>();
            foreach (var id in SubstanceLedgers.AllPrecursors)
                rows.Add(await ReadAsync(ledger, id, precursor: true));
            foreach (var id in SubstanceLedgers.AllCompounds)
                rows.Add(await ReadAsync(ledger, id, precursor: false));
            return Results.Ok(rows);
        });

        return app;
    }

    private static async Task<SubstanceLedgerRowDto> ReadAsync(
        TigerBeetleLedgerService ledger,
        LedgerId id,
        bool precursor)
    {
        var free = await ledger.GetPostedAsync(AccountId.From(SystemEntityIds.FreeSpace, id));
        var vault = await ledger.GetPostedAsync(AccountId.From(SystemEntityIds.SynthesisVault, id));
        var entropy = await ledger.GetPostedAsync(AccountId.From(SystemEntityIds.EntropySink, id));
        var created = precursor
            ? (await ledger.GetPostedAsync(AccountId.From(SystemEntityIds.BigBang, id))).DebitsPosted
            : (await ledger.GetPostedAsync(AccountId.From(SystemEntityIds.SynthesisMint, id))).DebitsPosted;

        var balanced = precursor && LedgerConservation.IsPrecursorConserved(created, free, vault, entropy);
        return new SubstanceLedgerRowDto
        {
            LedgerId = id.Value.ToString(),
            Name = precursor ? SubstanceNames.PrecursorName(id) : SubstanceNames.CompoundName(id),
            Tier = precursor ? "precursor" : "compound",
            Created = new QuantumMass(created),
            Free = new QuantumMass(free.Balance),
            Vault = new QuantumMass(vault.Balance),
            Entropy = new QuantumMass(entropy.Balance),
            Balanced = balanced,
        };
    }
}
