using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Features.Radar;
using Izotope.Server.Features.Turns;
using Izotope.Server.Models;
using Izotope.Server.Realtime;
using Microsoft.AspNetCore.Http;
using static Izotope.Server.Tests.ScanAntiSpamTestSupport;

namespace Izotope.Server.Tests;

public class InterstellarWaveTickTests
{
    private static readonly GlyphCodec Codec = new("interstellar-wave-test");
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly AuthenticatedPlayer Player = new()
    {
        PlayerId = 1001,
        ShipEntityId = 10,
        DisplayName = "Пилот",
    };

    [Fact]
    public async Task Interstellar_wave_hits_only_star_alerts_listening_ship_and_hides_composition_until_revealed()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var world = new WorldRepository(test.ConnectionString);
        await world.BulkInsertAsync(
        [
            Entity(10, EntityTemplates.PlayerShip, 0, 0, controller: 1001),
            Entity(20, EntityTemplates.Star, 1000, 0, controller: null,
                slots: Slots((SubstanceLedgers.Protium, 100UL)), properties: []),
            Entity(30, EntityTemplates.RockyPlanet, 1000, 500, controller: null, properties: []),
            Entity(40, EntityTemplates.PlayerShip, 2000, 0, controller: 1002),
        ]);

        var antenna = new AntennaRepository(test.ConnectionString);
        await antenna.SetWithUtcAsync(40, "receive", 0, null);
        var waves = new SignalWaveRepository(test.ConnectionString);
        var waveId = await waves.CreateWaveAsync(new SignalWaveRecord
        {
            SenderShipId = 10,
            SenderPlayerId = 1001,
            Kind = "interstellar_scan",
            OriginX = 0,
            OriginY = 0,
            AngleStart = 0,
            AngleEnd = 360,
            Speed = 108_000_000,
            MaxRadius = 400_000,
            CreatedTurn = 1,
            EmittedAtUtc = DateTimeOffset.UtcNow,
        });

        var echoes = new RadarEchoRepository(test.ConnectionString);
        var discovery = new PlayerDiscoveryRepository(test.ConnectionString);
        var timing = new RadarTimingOptions { TickIntervalSeconds = 1 };
        var handler = new SignalWaveTickHandler(
            waves, new RadarContactQuery(test.ConnectionString), antenna, null, null,
            Codec, echoes, timing, world, null, discovery);
        var now = DateTimeOffset.UtcNow;
        var buffer = new RealtimeBuffer();
        await handler.ProcessTickAsync(2, buffer, 1, now, CancellationToken.None);

        var alertEvents = buffer.Drain()
            .Where(e => e.Type == RealtimeEventTypes.RadarAlertReceived)
            .Select(e => Assert.IsType<PolarAlertPayload>(e.Payload))
            .ToList();
        var alert = Assert.Single(alertEvents);
        Assert.Equal("40", alert.EntityId);
        Assert.Equal("scan_alert", alert.Kind);

        var active = Assert.Single(await waves.GetActiveWavesAsync(), w => w.Id == waveId);
        Assert.Equal("interstellar_scan", active.Kind);
        Assert.Equal(30_000, active.CurrentRadius);

        var second = new RealtimeBuffer();
        await handler.ProcessTickAsync(3, second, 1, now.AddSeconds(2), CancellationToken.None);
        var echoEvents = second.Drain()
            .Where(e => e.Type == RealtimeEventTypes.EchoReceived)
            .Select(e => Assert.IsType<PolarEchoDto>(e.Payload))
            .ToList();
        var starEcho = Assert.Single(echoEvents);
        Assert.Equal("20", starEcho.EntityId);
        Assert.Equal(EntityTemplates.Star, starEcho.SignatureClass);
        Assert.True(starEcho.Charted);

        var record = await discovery.GetAsync(1001, 20, CancellationToken.None);
        Assert.NotNull(record);
        Assert.False(record!.CompositionRevealed);
        Assert.Null(record.CompositionSnapshotJson);

        var discoveriesResult = await RadarDiscoveriesEndpoint.HandleAsync(
            HttpWithPlayer(), null, world, discovery,
            new NavigationRepository(test.ConnectionString), Codec, CancellationToken.None);
        Assert.Equal(200, StatusOf(discoveriesResult));
        var discoveries = Assert.IsType<RadarDiscoveriesDto>(
            Assert.IsAssignableFrom<IValueHttpResult>(discoveriesResult).Value);
        var star = Assert.Single(discoveries.Discoveries, d => d.EntityId == "20");
        Assert.Null(star.TotalMass);
        Assert.Empty(star.Composition);
        Assert.Empty(star.Tiers);
        Assert.Equal("unscanned", star.CompositionSource);

        var contactResult = await RadarContactEndpoint.HandleAsync(
            HttpWithPlayer(), "20", "10", world, discovery,
            new NavigationRepository(test.ConnectionString), new RadarOptions(), Codec);
        Assert.Equal(200, StatusOf(contactResult));
        var card = Assert.IsType<RadarContactDetailsDto>(
            Assert.IsAssignableFrom<IValueHttpResult>(contactResult).Value);
        Assert.Equal("charted", card.Source);
        Assert.Null(card.TotalMass);
        Assert.Empty(card.Composition);
        Assert.Equal("unscanned", card.CompositionSource);

        var starEntity = await world.GetEntityWithSlotsAsync(20, CancellationToken.None);
        var snapshot = RadarCompositionSnapshotBuilder.BuildSnapshotJson(starEntity!);
        Assert.True(await discovery.RecordIfStaticAsync(
            1001, 20, EntityTemplates.Star, 1000, 0, Codec.EncodeStable(1000, 0),
            "Звезда-20", snapshot, now.AddMinutes(1), CancellationToken.None,
            compositionRevealed: true));
        Assert.True(await discovery.RecordIfStaticAsync(
            1001, 20, EntityTemplates.Star, 1000, 0, Codec.EncodeStable(1000, 0),
            "Звезда-20", null, now.AddMinutes(2), CancellationToken.None,
            compositionRevealed: false));
        var revealed = await discovery.GetAsync(1001, 20, CancellationToken.None);
        Assert.True(revealed!.CompositionRevealed);
        Assert.NotNull(revealed.CompositionSnapshotJson);

        var afterReveal = await RadarDiscoveriesEndpoint.HandleAsync(
            HttpWithPlayer(), null, world, discovery,
            new NavigationRepository(test.ConnectionString), Codec, CancellationToken.None);
        var revealedStar = Assert.IsType<RadarDiscoveriesDto>(
            Assert.IsAssignableFrom<IValueHttpResult>(afterReveal).Value)
            .Discoveries.Single(d => d.EntityId == "20");
        Assert.Equal("snapshot", revealedStar.CompositionSource);
        Assert.NotNull(revealedStar.TotalMass);
        Assert.NotEmpty(revealedStar.Composition);
    }

    private static DefaultHttpContext HttpWithPlayer()
    {
        var http = new DefaultHttpContext();
        http.Items["Player"] = Player;
        return http;
    }
}
