using System.Collections.Concurrent;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Realtime;

/// <summary>Горячее хранилище суб-квантовых остатков с периодическим чекпоинтом в БД.</summary>
public sealed class SimulationAccumulatorStore
{
    private readonly ConcurrentDictionary<long, AccumulatorState> _states = new();
    private readonly SimulationAccumulatorRepository? _repo;
    private readonly Func<IReadOnlyList<SimulationAccumulatorRecord>, CancellationToken, Task>? _saveBatch;
    private readonly object _flushLock = new();

    public SimulationAccumulatorStore(
        SimulationAccumulatorRepository? repo = null,
        Func<IReadOnlyList<SimulationAccumulatorRecord>, CancellationToken, Task>? saveBatch = null)
    {
        _repo = repo;
        _saveBatch = saveBatch;
    }

    public AccumulatorState Get(long entityId)
    {
        var state = _states.GetOrAdd(entityId, _ => new AccumulatorState());
        lock (state)
            return state;
    }

    public T Update<T>(long entityId, Func<AccumulatorState, T> mutate)
    {
        var state = _states.GetOrAdd(entityId, _ => new AccumulatorState());
        lock (state)
        {
            var result = mutate(state);
            state.IsDirty = true;
            return result;
        }
    }

    public void Update(long entityId, Action<AccumulatorState> mutate) =>
        Update<object?>(entityId, state =>
        {
            mutate(state);
            return null;
        });

    public void ClearDirty(long entityId)
    {
        if (_states.TryGetValue(entityId, out var state))
            lock (state)
                state.IsDirty = false;
    }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        if (_repo == null)
            return;
        var records = await _repo.LoadAllAsync(ct);
        foreach (var record in records)
        {
            var state = System.Text.Json.JsonSerializer.Deserialize<AccumulatorState>(record.StateJson)
                ?? new AccumulatorState();
            _states[record.EntityId] = state;
        }
    }

    public async Task FlushAsync(CancellationToken ct = default)
    {
        if (_repo == null && _saveBatch == null)
            return;
        lock (_flushLock)
        {
            // сериализация чекпоинта, чтобы ApplicationStopping не пересекался с таймером
        }

        var batch = new List<SimulationAccumulatorRecord>();
        foreach (var (entityId, state) in _states)
        {
            lock (state)
            {
                if (!state.IsDirty)
                    continue;
                batch.Add(new SimulationAccumulatorRecord(
                    entityId,
                    System.Text.Json.JsonSerializer.Serialize(state),
                    DateTimeOffset.UtcNow));
            }
        }

        if (batch.Count == 0)
            return;
        if (_saveBatch != null)
            await _saveBatch(batch, ct);
        else
            await _repo!.SaveBatchAsync(batch, ct);
        foreach (var item in batch)
            ClearDirty(item.EntityId);
    }

    public async Task CheckpointEntityAsync(long entityId, CancellationToken ct = default)
    {
        if ((_repo == null && _saveBatch == null) || !_states.TryGetValue(entityId, out var state))
            return;
        string? json = null;
        lock (state)
        {
            if (!state.IsDirty)
                return;
            json = System.Text.Json.JsonSerializer.Serialize(state);
        }

        var batch = new List<SimulationAccumulatorRecord>
        {
            new(entityId, json, DateTimeOffset.UtcNow),
        };
        if (_saveBatch != null)
            await _saveBatch(batch, ct);
        else
            await _repo!.SaveBatchAsync(batch, ct);
        ClearDirty(entityId);
    }
}
