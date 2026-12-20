namespace Izotope.Server.Realtime;

/// <summary>Событие, накопленное в пределах одного запроса или тика до рассылки.</summary>
public sealed record PendingRealtimeEvent(
    string Stream,
    long Turn,
    string Type,
    object Payload,
    string? CausationId = null);
