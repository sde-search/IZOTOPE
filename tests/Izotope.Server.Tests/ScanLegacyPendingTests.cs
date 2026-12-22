using System.Text.Json;
using Izotope.Core.Constants;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Realtime;
using Microsoft.AspNetCore.Http;
using static Izotope.Server.Tests.ScanAntiSpamTestSupport;

namespace Izotope.Server.Tests;

public class ScanLegacyPendingTests
{
    [Fact]
    public async Task Legacy_pending_without_arrival_utc_blocks_scan_and_reports_expiry()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var path = TempPath();
        try
        {
            var (world, properties, stats, profile, service, _) = await SetupAsync(test, path);
            var waves = new SignalWaveRepository(test.ConnectionString);
            await waves.AddPendingEchoAsync(new PendingEchoRecord
            {
                SenderPlayerId = 1001,
                SenderShipId = 10,
                TargetEntityId = 40,
                TargetX = 1000,
                TargetY = 0,
                TargetTemplate = EntityTemplates.RockyPlanet,
                HitTurn = 1,
                ArrivalTurn = 5,
                WaveId = 0,
                ArrivalUtc = null,
            });
            var timing = new RadarTimingOptions { TickIntervalSeconds = 1 };
            var before = DateTimeOffset.UtcNow;
            var snapshot = await SnapshotAsync(test, world, properties, stats, profile, null, timing);
            Assert.True(snapshot.ActiveScan.Active);
            Assert.Null(snapshot.ActiveScan.WaveId);
            Assert.Equal(1, snapshot.ActiveScan.PendingEchoes);
            Assert.NotNull(snapshot.ActiveScan.ExpiresAtUtc);
            Assert.InRange(
                snapshot.ActiveScan.ExpiresAtUtc!.Value,
                before.AddSeconds(4),
                DateTimeOffset.UtcNow.AddSeconds(7));

            var blocked = await RunPulseAsync(
                test, world, properties, stats, profile, service, "scan_pulse", timing: timing);
            Assert.Equal(409, StatusOf(blocked));
            var body = JsonSerializer.SerializeToElement(
                Assert.IsAssignableFrom<IValueHttpResult>(blocked).Value, Json);
            Assert.Equal("scan_in_progress", body.GetProperty("code").GetString());
            Assert.Equal(JsonValueKind.Null, body.GetProperty("activeWaveId").ValueKind);
            Assert.Equal(JsonValueKind.String, body.GetProperty("expiresAtUtc").ValueKind);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public async Task Multiple_pending_echoes_use_latest_arrival_utc()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var path = TempPath();
        try
        {
            var (world, properties, stats, profile, _, ledger) = await SetupAsync(test, path);
            var waves = new SignalWaveRepository(test.ConnectionString);
            var now = DateTimeOffset.UtcNow;
            foreach (var (waveId, seconds) in new[] { (11L, 60), (12L, 300) })
            {
                await waves.AddPendingEchoAsync(new PendingEchoRecord
                {
                    SenderPlayerId = 1001,
                    SenderShipId = 10,
                    TargetEntityId = 40 + waveId,
                    TargetX = 1000,
                    TargetY = 0,
                    TargetTemplate = EntityTemplates.RockyPlanet,
                    HitTurn = 1,
                    ArrivalTurn = 1,
                    WaveId = waveId,
                    ArrivalUtc = now.AddSeconds(seconds),
                });
            }

            var snapshot = await SnapshotAsync(test, world, properties, stats, profile, ledger);
            Assert.True(snapshot.ActiveScan.Active);
            Assert.Equal(11, snapshot.ActiveScan.WaveId);
            Assert.Equal(2, snapshot.ActiveScan.PendingEchoes);
            Assert.NotNull(snapshot.ActiveScan.ExpiresAtUtc);
            Assert.InRange(
                snapshot.ActiveScan.ExpiresAtUtc!.Value,
                now.AddSeconds(290),
                DateTimeOffset.UtcNow.AddSeconds(305));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
