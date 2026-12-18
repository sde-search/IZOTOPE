using System.Collections.Concurrent;

namespace Izotope.Server.Services;

/// <summary>
/// Сериализует мутирующие команды по одной сущности (корабль/станция), чтобы два
/// параллельных POST с разными Idempotency-Key не прочитали одно состояние дважды.
/// </summary>
public sealed class EntityCommandGate
{
    private readonly ConcurrentDictionary<long, SemaphoreSlim> _gates = new();

    public async Task<IDisposable> AcquireAsync(long entityId, CancellationToken ct = default)
    {
        var semaphore = _gates.GetOrAdd(entityId, _ => new SemaphoreSlim(1, 1));
        await semaphore.WaitAsync(ct);
        return new Lease(semaphore);
    }

    private sealed class Lease : IDisposable
    {
        private SemaphoreSlim? _semaphore;

        public Lease(SemaphoreSlim semaphore) => _semaphore = semaphore;

        public void Dispose()
        {
            var semaphore = Interlocked.Exchange(ref _semaphore, null);
            semaphore?.Release();
        }
    }
}
