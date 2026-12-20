using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Izotope.Server.Services;
using Microsoft.AspNetCore.SignalR;

namespace Izotope.Server.Realtime;

/// <summary>SignalR-хаб игрового Real-Time канала (/hubs/game).</summary>
public sealed class GameHub : Hub
{
    private readonly RealtimeTicketStore _tickets;
    private readonly StreamEventHistory _history;
    private readonly IServiceProvider _services;

    public GameHub(
        RealtimeTicketStore tickets,
        StreamEventHistory history,
        IServiceProvider services)
    {
        _tickets = tickets;
        _history = history;
        _services = services;
    }

    public override async Task OnConnectedAsync()
    {
        var http = Context.GetHttpContext();
        var player = http == null ? null : await ResolvePlayerAsync(http, Context.ConnectionAborted);
        if (player == null)
        {
            Context.Abort();
            return;
        }

        Context.Items["Player"] = player;
        await Groups.AddToGroupAsync(
            Context.ConnectionId, RealtimeStreams.WorldClock, Context.ConnectionAborted);
        await Groups.AddToGroupAsync(
            Context.ConnectionId, RealtimeStreams.Player(player.PlayerId), Context.ConnectionAborted);
        await base.OnConnectedAsync();
    }

    public Task<ClockPongDto> PingClockAsync(long clientSentUnixMs)
    {
        RequirePlayer();
        return Task.FromResult(new ClockPongDto
        {
            ClientSentUnixMs = clientSentUnixMs,
            ServerUtcMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        });
    }

    public async Task<SubscribeResultDto> SubscribeEntityAsync(string entityId, long? lastKnownSeq)
    {
        var player = RequirePlayer();
        if (!OwnedEntityRules.TryParseEntityId(entityId, out var id))
            throw new HubException("invalid_entity");

        var world = _services.GetService<WorldRepository>();
        if (world == null)
            throw new HubException("unavailable");
        var entity = await world.GetEntityWithSlotsAsync(id, Context.ConnectionAborted);
        if (entity == null)
            throw new HubException("not_found");
        if (!GameHubRules.CanAccessEntity(player, id, entity.ControllerPlayerId))
            throw new HubException("forbidden");

        var stream = RealtimeStreams.Entity(id);
        await Groups.AddToGroupAsync(Context.ConnectionId, stream, Context.ConnectionAborted);
        var lookup = _history.Lookup(stream, lastKnownSeq);
        return new SubscribeResultDto
        {
            Subscribed = true,
            CurrentSeq = lookup.CurrentSeq,
            ResyncRequired = lookup.ResyncRequired,
            MissedEvents = lookup.MissedEvents,
        };
    }

    public async Task UnsubscribeEntityAsync(string entityId)
    {
        RequirePlayer();
        if (!OwnedEntityRules.TryParseEntityId(entityId, out var id))
            throw new HubException("invalid_entity");
        await Groups.RemoveFromGroupAsync(
            Context.ConnectionId,
            RealtimeStreams.Entity(id),
            Context.ConnectionAborted);
    }

    private AuthenticatedPlayer RequirePlayer()
    {
        if (Context.Items.TryGetValue("Player", out var raw)
            && raw is AuthenticatedPlayer player)
            return player;
        throw new HubException("unauthorized");
    }

    private async Task<AuthenticatedPlayer?> ResolvePlayerAsync(
        HttpContext http,
        CancellationToken ct)
    {
        var ticket = http.Request.Query["ticket"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(ticket)
            && _tickets.TryConsumeTicket(ticket, out var ticketPlayer))
            return ticketPlayer;

        var auth = http.Request.Headers.Authorization.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(auth)
            || !auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            return null;

        var rawKey = auth["Bearer ".Length..].Trim();
        if (rawKey.Length == 0)
            return null;
        var players = _services.GetService<PlayerRepository>();
        if (players == null)
            return null;
        var record = await players.FindActiveByKeyHashAsync(
            ApiKeyHasher.HashSha256Hex(rawKey), ct);
        if (record == null)
            return null;
        return new AuthenticatedPlayer
        {
            PlayerId = record.Id,
            DisplayName = record.DisplayName,
            ShipEntityId = record.ShipEntityId,
            KeyPrefix = record.KeyPrefix,
        };
    }
}
