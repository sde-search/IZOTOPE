using System.Text.Json.Serialization;

namespace Izotope.Server.Realtime;

/// <summary>Ответ POST /api/auth/realtime-ticket.</summary>
public sealed record RealtimeTicketResponse
{
    [JsonPropertyName("ticket")]
    public required string Ticket { get; init; }

    [JsonPropertyName("expiresInSeconds")]
    public int ExpiresInSeconds { get; init; } = RealtimeTicketStore.TtlSeconds;

    [JsonPropertyName("hubUrl")]
    public string HubUrl { get; init; } = "/hubs/game";
}
