namespace Izotope.Core.Storage;

public interface IAntennaRepository
{
    Task<(string Mode, long OfflineUntilTurn)> GetAsync(long shipEntityId, CancellationToken ct = default);
    Task SetModeAsync(long shipEntityId, string mode, long offlineUntilTurn, CancellationToken ct = default);
}