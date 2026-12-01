using System.Text.Json;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;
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

    public PgWorldOverviewProvider(
        WorldRepository repository,
        TigerBeetleLedgerService? ledger = null,
        uint substanceLedgerId = 1)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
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
        var freePosted = await _ledger!.GetPostedAsync(AccountId.From(SystemEntityIds.FreeSpace, ledgerId));
        var vaultPosted = await _ledger.GetPostedAsync(AccountId.From(SystemEntityIds.SynthesisVault, ledgerId));
        var entropyPosted = await _ledger.GetPostedAsync(AccountId.From(SystemEntityIds.EntropySink, ledgerId));
        var bigBangPosted = await _ledger.GetPostedAsync(AccountId.From(SystemEntityIds.BigBang, ledgerId));

        var emitted = bigBangPosted.DebitsPosted;
        var isBalanced = LedgerConservation.IsPrecursorConserved(emitted, freePosted, vaultPosted, entropyPosted);
        var locked = vaultPosted.Balance + entropyPosted.Balance;

        var templateMasses = TryLoadEntityMasses();
        var allocations = new List<AccountAllocationDto>();
        if (templateMasses != null)
        {
            foreach (var (templateName, count) in templateCounts)
            {
                if (!templateMasses.TryGetValue(templateName, out var perEntityMass))
                    continue;

                allocations.Add(new AccountAllocationDto
                {
                    TemplateName = templateName,
                    EntityCount = count,
                    AllocatedMass = new QuantumMass(perEntityMass * (ulong)count),
                });
            }
        }

        return new ConservationSummaryDto
        {
            TotalEmitted = new QuantumMass(emitted),
            AllocatedToEntities = new QuantumMass(locked),
            RemainingFreeSpace = new QuantumMass(freePosted.Balance),
            AllocatedByTemplate = allocations,
            IsBalanced = isBalanced,
        };
    }

    /// <summary>
    /// Каталожные массы шаблонов из genesis_config.json, если файл лежит в дереве исходников.
    /// В уравнение баланса не входят: там только проводки леджера.
    /// </summary>
    private static Dictionary<string, UInt128>? TryLoadEntityMasses()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var path = Path.Combine(dir.FullName, "src", "Izotope.Genesis", "Data", "genesis_config.json");
            if (File.Exists(path))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                if (!doc.RootElement.TryGetProperty("entityMasses", out var masses))
                    return null;

                var map = new Dictionary<string, UInt128>(StringComparer.Ordinal);
                foreach (var prop in masses.EnumerateObject())
                {
                    if (prop.Value.GetString() is { } text)
                        map[prop.Name] = UInt128.Parse(text);
                }

                return map;
            }

            dir = dir.Parent;
        }

        return null;
    }
}