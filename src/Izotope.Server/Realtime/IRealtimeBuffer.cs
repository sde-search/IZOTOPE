namespace Izotope.Server.Realtime;

/// <summary>Scoped-буфер событий, накопленных за HTTP-запрос или тик.</summary>
public interface IRealtimeBuffer
{
    void SetCausationId(string? causationId);
    void Enqueue(string stream, long turn, string type, object payload);
    IReadOnlyList<PendingRealtimeEvent> Drain();
    void Clear();
}
