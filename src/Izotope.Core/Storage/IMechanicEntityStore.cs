namespace Izotope.Core.Storage;

/// <summary>Минимальное хранилище для фазы механик.</summary>
public interface IMechanicEntityStore
{
    Task<IReadOnlyList<WorldEntityRecord>> GetEntitiesWithPropertiesAsync(CancellationToken ct = default);
    Task UpdateMechanicStateAsync(long entityId, string mechanicKey, string json, CancellationToken ct = default);
    Task<string> GetMechanicStateAsync(long entityId, string mechanicKey, CancellationToken ct = default);
}
