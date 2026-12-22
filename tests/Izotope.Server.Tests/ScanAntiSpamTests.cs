using System.Text.Json;
using Izotope.Core.Constants;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Izotope.Server.Realtime;
using Microsoft.AspNetCore.Http;
using static Izotope.Server.Tests.ScanAntiSpamTestSupport;

namespace Izotope.Server.Tests;

public class ScanAntiSpamTests
{
    [Fact]
    public async Task Repeated_pulse_while_wave_active_returns_409_and_spends_nothing()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var path = TempPath();
        try
        {
            var (world, properties, stats, profile, service, ledger) = await SetupAsync(test, path);

            var first = await RunPulseAsync(test, world, properties, stats, profile, service, "scan_pulse");
            Assert.Equal(200, StatusOf(first));
            var firstBody = JsonSerializer.SerializeToElement(
                Assert.IsAssignableFrom<IValueHttpResult>(first).Value, Json);
            var waveId = firstBody.GetProperty("waveId").GetInt64();
            Assert.Equal(
                new QuantumMass((UInt128)1100),
                await ledger.GetBalanceAsync(AccountId.From(new EntityId(10), SubstanceLedgers.Protium)));
            Assert.Equal(
                new QuantumMass((UInt128)100),
                await ledger.GetBalanceAsync(AccountId.From(new EntityId(10), SubstanceLedgers.Slag)));

            var snapshot = await SnapshotAsync(test, world, properties, stats, profile, ledger);
            Assert.True(snapshot.ActiveScan.Active);
            Assert.Equal(waveId, snapshot.ActiveScan.WaveId);
            Assert.Equal("scan_pulse", snapshot.ActiveScan.Kind);
            Assert.Equal(0, snapshot.ActiveScan.AngleStart);
            Assert.Equal(360, snapshot.ActiveScan.AngleEnd);
            Assert.True(snapshot.ActiveScan.MaxRadius > 0);
            Assert.NotNull(snapshot.ActiveScan.ExpiresAtUtc);
            Assert.Equal(0, snapshot.ActiveScan.PendingEchoes);

            var second = await RunPulseAsync(test, world, properties, stats, profile, service, "scan_pulse");
            Assert.Equal(409, StatusOf(second));
            var body = JsonSerializer.SerializeToElement(
                Assert.IsAssignableFrom<IValueHttpResult>(second).Value, Json);
            Assert.Equal("Сканирование уже выполняется", body.GetProperty("error").GetString());
            Assert.Equal("scan_in_progress", body.GetProperty("code").GetString());
            Assert.Equal(waveId, body.GetProperty("activeWaveId").GetInt64());
            Assert.Equal(JsonValueKind.String, body.GetProperty("expiresAtUtc").ValueKind);

            // Повторный отказ не списал топливо и не создал новую волну.
            Assert.Equal(
                new QuantumMass((UInt128)1100),
                await ledger.GetBalanceAsync(AccountId.From(new EntityId(10), SubstanceLedgers.Protium)));
            Assert.Equal(
                new QuantumMass((UInt128)100),
                await ledger.GetBalanceAsync(AccountId.From(new EntityId(10), SubstanceLedgers.Slag)));
            var waves = await new SignalWaveRepository(test.ConnectionString).GetActiveWavesAsync();
            Assert.Single(waves, w => w.SenderShipId == 10 && w.Kind == "scan_pulse");
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public async Task Pending_echo_blocks_pulse_until_delivered_then_scan_is_allowed()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var path = TempPath();
        try
        {
            var (world, properties, stats, profile, service, ledger) = await SetupAsync(test, path);
            var waves = new SignalWaveRepository(test.ConnectionString);

            var first = await RunPulseAsync(test, world, properties, stats, profile, service, "scan_pulse");
            Assert.Equal(200, StatusOf(first));
            var wave = Assert.Single(await waves.GetActiveWavesAsync(), w => w.SenderShipId == 10);
            await waves.AdvanceOrDeleteWaveAsync(wave.Id, wave.MaxRadius, wave.MaxRadius);
            Assert.Empty(await waves.GetActiveWavesAsync());

            var arrival = DateTimeOffset.UtcNow.AddMinutes(1);
            await waves.AddPendingEchoAsync(new PendingEchoRecord
            {
                SenderPlayerId = 1001,
                SenderShipId = 10,
                TargetEntityId = 40,
                TargetX = 1000,
                TargetY = 0,
                TargetTemplate = EntityTemplates.RockyPlanet,
                HitTurn = 1,
                ArrivalTurn = 1,
                WaveId = 777,
                ArrivalUtc = arrival,
            });

            var pendingSnapshot = await SnapshotAsync(test, world, properties, stats, profile, ledger);
            Assert.True(pendingSnapshot.ActiveScan.Active);
            Assert.Equal(777, pendingSnapshot.ActiveScan.WaveId);
            Assert.Equal(1, pendingSnapshot.ActiveScan.PendingEchoes);
            Assert.NotNull(pendingSnapshot.ActiveScan.ExpiresAtUtc);

            var blocked = await RunPulseAsync(test, world, properties, stats, profile, service, "scan_pulse");
            Assert.Equal(409, StatusOf(blocked));
            var blockedBody = JsonSerializer.SerializeToElement(
                Assert.IsAssignableFrom<IValueHttpResult>(blocked).Value, Json);
            Assert.Equal("scan_in_progress", blockedBody.GetProperty("code").GetString());
            Assert.Equal(777, blockedBody.GetProperty("activeWaveId").GetInt64());
            Assert.Equal(
                new QuantumMass((UInt128)1100),
                await ledger.GetBalanceAsync(AccountId.From(new EntityId(10), SubstanceLedgers.Protium)));
            Assert.Equal(
                new QuantumMass((UInt128)100),
                await ledger.GetBalanceAsync(AccountId.From(new EntityId(10), SubstanceLedgers.Slag)));

            // Доставка эха удаляет pending; новый скан разрешён.
            var arrived = await waves.PopArrivedEchoesAsync(1, arrival.AddSeconds(5));
            Assert.Single(arrived);

            var idleSnapshot = await SnapshotAsync(test, world, properties, stats, profile, ledger);
            Assert.False(idleSnapshot.ActiveScan.Active);
            Assert.Equal(0, idleSnapshot.ActiveScan.PendingEchoes);
            Assert.Null(idleSnapshot.ActiveScan.WaveId);

            var allowed = await RunPulseAsync(test, world, properties, stats, profile, service, "scan_pulse");
            Assert.Equal(200, StatusOf(allowed));
            Assert.Equal(
                new QuantumMass((UInt128)1000),
                await ledger.GetBalanceAsync(AccountId.From(new EntityId(10), SubstanceLedgers.Protium)));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public async Task Chat_does_not_block_scan_and_scan_does_not_block_chat()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;

        var path = TempPath();
        try
        {
            var (world, properties, stats, profile, service, _) = await SetupAsync(test, path);
            var waves = new SignalWaveRepository(test.ConnectionString);

            var chatFirst = await RunPulseAsync(
                test, world, properties, stats, profile, service, "chat_message", "привет");
            Assert.Equal(200, StatusOf(chatFirst));
            Assert.Single(await waves.GetActiveWavesAsync(), w => w.Kind == "chat_message");

            var scan = await RunPulseAsync(test, world, properties, stats, profile, service, "scan_pulse");
            Assert.Equal(200, StatusOf(scan));

            var chatWhileScanning = await RunPulseAsync(
                test, world, properties, stats, profile, service, "chat_message", "ещё привет");
            Assert.Equal(200, StatusOf(chatWhileScanning));

            var scanAgain = await RunPulseAsync(test, world, properties, stats, profile, service, "scan_pulse");
            Assert.Equal(409, StatusOf(scanAgain));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
