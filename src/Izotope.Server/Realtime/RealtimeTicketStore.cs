using System.Collections.Concurrent;
using System.Security.Cryptography;
using Izotope.Server.Models;

namespace Izotope.Server.Realtime;

/// <summary>Одноразовые тикеты для подключения браузера к SignalR (TTL 30 секунд).</summary>
public sealed class RealtimeTicketStore
{
    public const int TtlSeconds = 30;
    private readonly ConcurrentDictionary<string, TicketEntry> _tickets = new();

    public string CreateTicket(AuthenticatedPlayer player) =>
        CreateTicket(player, TimeSpan.FromSeconds(TtlSeconds));

    public string CreateTicket(AuthenticatedPlayer player, TimeSpan lifetime)
    {
        ArgumentNullException.ThrowIfNull(player);
        PurgeExpired();
        var bytes = RandomNumberGenerator.GetBytes(32);
        var ticket = Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
        _tickets[ticket] = new TicketEntry(player, DateTimeOffset.UtcNow.Add(lifetime));
        return ticket;
    }

    public bool TryConsumeTicket(string ticket, out AuthenticatedPlayer player)
    {
        player = null!;
        if (string.IsNullOrWhiteSpace(ticket))
            return false;

        if (!_tickets.TryRemove(ticket.Trim(), out var entry))
            return false;
        if (entry.ExpiresAt <= DateTimeOffset.UtcNow)
            return false;

        player = entry.Player;
        return true;
    }

    private void PurgeExpired()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var pair in _tickets)
        {
            if (pair.Value.ExpiresAt <= now)
                _tickets.TryRemove(pair.Key, out _);
        }
    }

    private sealed record TicketEntry(AuthenticatedPlayer Player, DateTimeOffset ExpiresAt);
}
