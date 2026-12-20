using Izotope.Core.Constants;
using Izotope.Core.Storage;
using Izotope.Core.Simulation;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Реализация IWorldOverviewProvider, читающая данные из PostgreSQL и TigerBeetle.
/// </summary>
public sealed class PgWorldOverviewProvider : IWorldOverviewProvider
{
    private readonly WorldRepository _repository;
    private readonly PlayerRepository? _players;
    private readonly ILedgerService? _ledger;
    private readonly uint _substanceLedgerId;
    private readonly GlyphCodec _codec;

    public PgWorldOverviewProvider(
        WorldRepository repository,
        GlyphCodec codec,
        PlayerRepository? players = null,
        ILedgerService? ledger = null,
        uint substanceLedgerId = 1)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _codec = codec ?? throw new ArgumentNullException(nameof(codec));
        _players = players;
        _ledger = ledger;
        _substanceLedgerId = substanceLedgerId;
    }

    public async Task<WorldOverviewResponse> GetOverviewAsync()
    {
        var totalCount = await _repository.GetTotalEntityCountAsync();

        if (totalCount == 0)
        {
            return new WorldOverviewResponse();
        }

        // Счётчики по шаблонам
        var templateCounts = await _repository.GetEntityCountsByTemplateAsync();
        var entityTemplateCounts = templateCounts
            .Select(tc => new EntityTemplateCountDto
            {
                TemplateName = tc.TemplateName,
                Count = tc.Count,
            })
            .ToList();

        var allEntities = await _repository.GetAllEntitiesAsync();
        var substanceLocations = WorldOverviewMath.SubstanceLocations(
            allEntities.Take(200), _codec.EncodeStable, limit: 300);
        var player = _players == null ? null : await _players.FindByIdAsync(1001);
        var ship = WorldOverviewMath.PlayerShip(allEntities, player);

        // Сводка закона сохранения
        ConservationSummaryDto? conservationSummary = null;
        if (_ledger != null)
        {
            conservationSummary = await BuildConservationSummaryAsync(allEntities);
        }

        return new WorldOverviewResponse
        {
            IsWorldGenerated = totalCount > 0,
            ConservationSummary = conservationSummary,
            EntityTemplateCounts = entityTemplateCounts,
            SubstanceLocations = substanceLocations,
            PlayerShip = ship != null
                ? new PlayerShipCoordinatesDto
                {
                    EntityId = new EntityId((ulong)ship.Id),
                    Glyph = _codec.EncodeStable(ship.X, ship.Y),
                }
                : null,
        };
    }

    private async Task<ConservationSummaryDto> BuildConservationSummaryAsync(
        IReadOnlyList<WorldEntityRecord> entities)
    {
        var lookupIds = new List<AccountId>(SubstanceLedgers.AllPrecursors.Count * (entities.Count + 4));
        foreach (var prec in SubstanceLedgers.AllPrecursors)
        {
            lookupIds.Add(AccountId.From(SystemEntityIds.BigBang, prec));
            lookupIds.Add(AccountId.From(SystemEntityIds.FreeSpace, prec));
            lookupIds.Add(AccountId.From(SystemEntityIds.SynthesisVault, prec));
            lookupIds.Add(AccountId.From(SystemEntityIds.EntropySink, prec));
            foreach (var entity in entities)
                lookupIds.Add(AccountId.From(new EntityId((ulong)entity.Id), prec));
        }

        var posted = await _ledger!.GetPostedBatchAsync(lookupIds);
        PostedAmounts Get(EntityId eid, LedgerId lid) =>
            posted.GetValueOrDefault(AccountId.From(eid, lid), new PostedAmounts(UInt128.Zero, UInt128.Zero));

        var allocations = WorldOverviewMath.AllocatedByTemplate(entities);
        var totalAllocated = allocations.Aggregate(
            UInt128.Zero,
            (sum, allocation) => sum + allocation.AllocatedMass.Value);

        UInt128 totalEmitted = UInt128.Zero;
        UInt128 totalFree = UInt128.Zero;
        var allBalanced = true;

        foreach (var prec in SubstanceLedgers.AllPrecursors)
        {
            var freePosted = Get(SystemEntityIds.FreeSpace, prec);
            var vaultPosted = Get(SystemEntityIds.SynthesisVault, prec);
            var entropyPosted = Get(SystemEntityIds.EntropySink, prec);
            var emitted = Get(SystemEntityIds.BigBang, prec).DebitsPosted;

            UInt128 entityBalance = UInt128.Zero;
            foreach (var entity in entities)
                entityBalance += Get(new EntityId((ulong)entity.Id), prec).Balance;

            allBalanced &= emitted > UInt128.Zero
                && LedgerConservation.IsPrecursorConserved(
                    emitted, freePosted, vaultPosted, entropyPosted, entityBalance);
            totalEmitted += emitted;
            totalFree += freePosted.Balance;
        }

        return new ConservationSummaryDto
        {
            TotalEmitted = new QuantumMass(totalEmitted),
            AllocatedToEntities = new QuantumMass(totalAllocated),
            RemainingFreeSpace = new QuantumMass(totalFree),
            AllocatedByTemplate = allocations,
            IsBalanced = allBalanced,
        };
    }
}
