using Izotope.Core.Constants;
using Izotope.Infrastructure.Postgres;
using Izotope.Infrastructure.TigerBeetle;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Реализация IWorldOverviewProvider, читающая данные из PostgreSQL и TigerBeetle.
/// </summary>
public sealed class PgWorldOverviewProvider : IWorldOverviewProvider
{
    private readonly WorldRepository _repository;
    private readonly TigerBeetleLedgerService? _ledger;
    private readonly uint _substanceLedgerId;
    private readonly string _totalUniverseMass;

    public PgWorldOverviewProvider(
        WorldRepository repository,
        TigerBeetleLedgerService? ledger = null,
        uint substanceLedgerId = 1,
        string totalUniverseMass = "100000000000000000000000000000000")
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _ledger = ledger;
        _substanceLedgerId = substanceLedgerId;
        _totalUniverseMass = totalUniverseMass;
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

        // Сущности (первые 200)
        var entities = await _repository.GetEntitiesAsync(limit: 200);

        var ship = await _repository.GetFirstByTemplateAsync("PlayerShip");

        var substanceLocations = entities
            .Select(e => new SubstanceLocationDto
            {
                EntityName = e.DisplayName,
                X = e.X,
                Y = e.Y,
                SubstanceName = "PrimordialMatter",
                Amount = new QuantumMass(1_000_000),
            })
            .ToList();

        // Сводка закона сохранения
        ConservationSummaryDto? conservationSummary = null;
        if (_ledger != null)
        {
            conservationSummary = await BuildConservationSummaryAsync(templateCounts);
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
                    X = ship.X,
                    Y = ship.Y,
                }
                : null,
        };
    }

    private async Task<ConservationSummaryDto> BuildConservationSummaryAsync(
        IReadOnlyList<(string TemplateName, long Count)> templateCounts)
    {
        var ledgerId = new LedgerId(_substanceLedgerId);
        var totalMass = UInt128.Parse(_totalUniverseMass);

        // Балансы системных счетов
        var freeSpaceAccount = AccountId.From(SystemEntityIds.FreeSpace, ledgerId);
        var freeSpaceBalance = await _ledger!.GetBalanceAsync(freeSpaceAccount);

        // Считаем выделенную массу по шаблонам
        var templateMassMap = new Dictionary<string, UInt128>
        {
            ["Star"] = UInt128.Parse("1500000000000000000"),
            ["RockyPlanet"] = UInt128.Parse("170000000000000000"),
            ["GasPlanet"] = UInt128.Parse("350000000000000000"),
            ["PlayerShip"] = new UInt128(0, 5_000_000),
        };

        var allocations = new List<AccountAllocationDto>();
        var totalAllocated = UInt128.Zero;

        foreach (var (templateName, count) in templateCounts)
        {
            if (!templateMassMap.TryGetValue(templateName, out var perEntityMass))
                continue;

            var allocated = perEntityMass * (ulong)count;
            totalAllocated += allocated;

            allocations.Add(new AccountAllocationDto
            {
                TemplateName = templateName,
                EntityCount = count,
                AllocatedMass = new QuantumMass(allocated),
            });
        }

        return new ConservationSummaryDto
        {
            TotalEmitted = new QuantumMass(totalMass),
            AllocatedToEntities = new QuantumMass(totalAllocated),
            RemainingFreeSpace = freeSpaceBalance,
            AllocatedByTemplate = allocations,
            IsBalanced = (totalAllocated + freeSpaceBalance.Value) == totalMass,
        };
    }
}