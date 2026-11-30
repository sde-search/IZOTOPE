using Izotope.Core.Constants;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Features.WorldOverview;

/// <summary>
/// Реализация IWorldOverviewProvider, читающая данные из PostgreSQL.
/// </summary>
public sealed class PgWorldOverviewProvider : IWorldOverviewProvider
{
    private readonly WorldRepository _repository;

    public PgWorldOverviewProvider(WorldRepository repository)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
    }

    public async Task<WorldOverviewResponse> GetOverviewAsync()
    {
        // Проверяем, есть ли сущности в мире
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

        // Сущности (первые 200) для распределения вещества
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

        return new WorldOverviewResponse
        {
            IsWorldGenerated = totalCount > 0,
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
}