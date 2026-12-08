using Izotope.Core.Constants;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Postgres;
using Izotope.Infrastructure.TigerBeetle;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

using Izotope.Core.Storage;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Служебный реестр: сколько каждого из 58 веществ создано и сводка по видам тел/сред.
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
                return Results.Ok(new SubstanceLedgerResponse());

            var lookupIds = new List<AccountId>(SubstanceLedgers.AllSubstances.Count * 5 + 20);
            foreach (var sub in SubstanceLedgers.AllSubstances)
            {
                if (SubstanceLedgers.GetTier(sub) == 0)
                    lookupIds.Add(AccountId.From(SystemEntityIds.BigBang, sub));
                lookupIds.Add(AccountId.From(SystemEntityIds.FreeSpace, sub));
                lookupIds.Add(AccountId.From(SystemEntityIds.SynthesisVault, sub));
                lookupIds.Add(AccountId.From(SystemEntityIds.EntropySink, sub));
                lookupIds.Add(AccountId.From(SystemEntityIds.SynthesisMint, sub));
            }

            foreach (var (_, envEid, sub) in EntityCompositions.Environments)
                lookupIds.Add(AccountId.From(envEid, sub));

            var worldRepo = services.GetService<WorldRepository>();
            var ship = worldRepo != null ? await worldRepo.GetFirstByTemplateAsync("PlayerShip") : null;
            if (ship != null)
            {
                var shipEid = new EntityId((ulong)ship.Id);
                lookupIds.Add(AccountId.From(shipEid, SubstanceLedgers.Protium));
                foreach (var (sub, _) in EntityCompositions.ByTemplate["PlayerShip"])
                    lookupIds.Add(AccountId.From(shipEid, sub));
            }

            var posted = await ledger.GetPostedBatchAsync(lookupIds);
            PostedAmounts Get(EntityId eid, LedgerId sub) =>
                posted.GetValueOrDefault(AccountId.From(eid, sub), new PostedAmounts(UInt128.Zero, UInt128.Zero));

            var rows = new List<SubstanceLedgerRowDto>(SubstanceLedgers.AllSubstances.Count);
            foreach (var sub in SubstanceLedgers.AllSubstances)
            {
                var tier = SubstanceLedgers.GetTier(sub);
                var free = Get(SystemEntityIds.FreeSpace, sub);
                var vault = Get(SystemEntityIds.SynthesisVault, sub);
                var entropy = Get(SystemEntityIds.EntropySink, sub);
                var created = tier == 0
                    ? Get(SystemEntityIds.BigBang, sub).DebitsPosted
                    : Get(SystemEntityIds.SynthesisMint, sub).DebitsPosted;

                var balanced = tier == 0
                    && created > UInt128.Zero
                    && LedgerConservation.IsPrecursorConserved(created, free, vault, entropy);

                rows.Add(new SubstanceLedgerRowDto
                {
                    LedgerId = sub.Value.ToString(),
                    Name = SubstanceNames.GetName(sub),
                    Tier = $"tier{tier}",
                    Created = new QuantumMass(created),
                    Free = new QuantumMass(free.Balance),
                    Vault = new QuantumMass(vault.Balance),
                    Entropy = new QuantumMass(entropy.Balance),
                    Balanced = balanced,
                });
            }

            var byBodyKind = BuildBodySummary(Get, ship);
            return Results.Ok(new SubstanceLedgerResponse
            {
                Substances = rows,
                ByBodyKind = byBodyKind,
            });
        });

        return app;
    }

    private static List<SubstanceBodySummaryDto> BuildBodySummary(
        Func<EntityId, LedgerId, PostedAmounts> get,
        WorldEntityRecord? ship)
    {
        var list = new List<SubstanceBodySummaryDto>();

        void AddBodyTemplate(string bodyKind, string templateName)
        {
            foreach (var (sub, _) in EntityCompositions.ByTemplate[templateName])
            {
                var minted = get(SystemEntityIds.SynthesisMint, sub).DebitsPosted;
                list.Add(new SubstanceBodySummaryDto
                {
                    BodyKind = bodyKind,
                    LedgerId = sub.Value.ToString(),
                    SubstanceName = SubstanceNames.GetName(sub),
                    Amount = new QuantumMass(minted),
                });
            }
        }

        AddBodyTemplate("Звезда", "Star");
        AddBodyTemplate("Каменная планета", "RockyPlanet");
        AddBodyTemplate("Газовая планета", "GasPlanet");

        if (ship != null)
        {
            var shipEid = new EntityId((ulong)ship.Id);
            foreach (var (sub, _) in EntityCompositions.ByTemplate["PlayerShip"])
            {
                list.Add(new SubstanceBodySummaryDto
                {
                    BodyKind = "Корабль",
                    LedgerId = sub.Value.ToString(),
                    SubstanceName = SubstanceNames.GetName(sub),
                    Amount = new QuantumMass(get(shipEid, sub).Balance),
                });
            }
            list.Add(new SubstanceBodySummaryDto
            {
                BodyKind = "Корабль",
                LedgerId = SubstanceLedgers.Protium.Value.ToString(),
                SubstanceName = SubstanceNames.GetName(SubstanceLedgers.Protium),
                Amount = new QuantumMass(get(shipEid, SubstanceLedgers.Protium).Balance),
            });
        }

        foreach (var (bodyKind, envEid, sub) in EntityCompositions.Environments)
        {
            list.Add(new SubstanceBodySummaryDto
            {
                BodyKind = bodyKind switch
                {
                    "Asteroids" => "Астероиды",
                    "Comets" => "Кометы",
                    "VoidDust" => "Пыль",
                    "DerelictScrap" => "Лом",
                    _ => "Аномалия",
                },
                LedgerId = sub.Value.ToString(),
                SubstanceName = SubstanceNames.GetName(sub),
                Amount = new QuantumMass(get(envEid, sub).Balance),
            });
        }

        return list;
    }
}
