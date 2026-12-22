using Izotope.Server.Models;
using Izotope.Server.Realtime;

namespace Izotope.Server.Tests;

public class RealtimeTicketStoreTests
{
    private static AuthenticatedPlayer Player => new()
    {
        PlayerId = 1001,
        DisplayName = "Пилот",
        ShipEntityId = 33720,
        KeyPrefix = "izo_8ef2",
    };

    [Fact]
    public void Ticket_is_generated_and_consumed_once()
    {
        var store = new RealtimeTicketStore();
        var ticket = store.CreateTicket(Player);

        Assert.False(string.IsNullOrWhiteSpace(ticket));
        Assert.True(store.TryConsumeTicket(ticket, out var player));
        Assert.Equal(1001, player.PlayerId);
        Assert.Equal(33720, player.ShipEntityId);

        Assert.False(store.TryConsumeTicket(ticket, out _));
    }

    [Fact]
    public void Expired_ticket_is_rejected()
    {
        var store = new RealtimeTicketStore();
        var ticket = store.CreateTicket(Player, TimeSpan.FromMilliseconds(-1));

        Assert.False(store.TryConsumeTicket(ticket, out _));
    }

    [Fact]
    public void Blank_ticket_is_rejected()
    {
        var store = new RealtimeTicketStore();
        Assert.False(store.TryConsumeTicket("", out _));
        Assert.False(store.TryConsumeTicket("   ", out _));
    }

    [Fact]
    public void Entity_access_allows_own_ship_and_controlled_entity_only()
    {
        Assert.True(GameHubRules.CanAccessEntity(Player, 33720, null));
        Assert.True(GameHubRules.CanAccessEntity(Player, 34062, 1001));
        Assert.False(GameHubRules.CanAccessEntity(Player, 34063, 1002));
        Assert.False(GameHubRules.CanAccessEntity(Player, 34064, null));
    }
}
