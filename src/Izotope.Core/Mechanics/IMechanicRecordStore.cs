using Izotope.Core.Constants;

namespace Izotope.Core.Mechanics;

/// <summary>Приватное хранилище механики (заготовка для будущих механик).</summary>
public interface IMechanicRecordStore
{
    Task<string?> GetAsync(string mechanicKey, EntityId entity, CancellationToken ct = default);
    Task SetAsync(string mechanicKey, EntityId entity, string json, CancellationToken ct = default);
}
