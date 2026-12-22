using Izotope.Core.Constants;

namespace Izotope.Core.Storage;

/// <summary>
/// Хранилище сущностей мира (world_entities).
/// </summary>
public interface IWorldRepository
{
    Task BulkInsertAsync(IReadOnlyList<WorldEntityRecord> records, CancellationToken ct = default);
    Task ClearAllAsync(CancellationToken ct = default);
    Task<IReadOnlyList<(string TemplateName, long Count)>> GetEntityCountsByTemplateAsync(CancellationToken ct = default);
    Task<long> GetTotalEntityCountAsync(CancellationToken ct = default);
    Task<IReadOnlyList<WorldEntityRecord>> GetEntitiesAsync(int limit = 200, int offset = 0, CancellationToken ct = default);
    Task<WorldEntityRecord?> GetFirstByTemplateAsync(string templateName, CancellationToken ct = default);
    Task<IReadOnlyList<WorldMapPoint>> GetAllMapPointsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<(long Id, long X, long Y)>> GetAllPlayerShipsAsync(CancellationToken ct = default);
    Task<long?> FindNearestStarIdAsync(long x, long y, CancellationToken ct = default);
    Task<WorldEntityRecord?> GetEntityWithSlotsAsync(long entityId, CancellationToken ct = default);
    Task UpdateSlotsAsync(long entityId, string slotsJson, CancellationToken ct = default);
}

/// <summary>
/// Временная запись сущности для передачи между слоями.
/// </summary>
public sealed class WorldEntityRecord
{
    public long Id { get; init; }
    public string TemplateName { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public long X { get; init; }
    public long Y { get; init; }
    public string SlotsJson { get; init; } = "{}";
    public long? ParentEntityId { get; init; }

    /// <summary>Id чертежа, по которому рождена сущность (lab или встроенный).</summary>
    public string? BlueprintId { get; init; }

    /// <summary>Id свойств, подключённых в графе чертежа.</summary>
    public IReadOnlyList<string> Properties { get; init; } = [];

    /// <summary>JSON состояния механик (ключ механики → данные).</summary>
    public string State { get; init; } = "{}";

    /// <summary>Id игрока-владельца сущности; null — нейтральная сущность мира.</summary>
    public long? ControllerPlayerId { get; init; }
}

/// <summary>
/// Точка на технической карте.
/// Kind: 0 = Star, 1 = RockyPlanet, 2 = GasPlanet, 3 = PlayerShip, 4 = BuiltObject, 5 = Civilization, 255 = Other.
/// </summary>
public readonly record struct WorldMapPoint(
    long Id,
    byte Kind,
    string Name,
    long X,
    long Y,
    string? BlueprintId = null);