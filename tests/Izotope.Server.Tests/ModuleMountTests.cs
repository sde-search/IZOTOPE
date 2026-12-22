using System.Text.Json;
using Izotope.Core.Constants;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Glyphs;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Features.Mechanics.Objects;
using Izotope.Server.Features.Modules;
using Izotope.Server.Features.Radar;
using Izotope.Server.Realtime;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Http;
using static Izotope.Server.Tests.ScanAntiSpamTestSupport;

namespace Izotope.Server.Tests;

public class ModuleMountTests
{
    private static ModuleMountService Service(
        PostgresLedgerTestContext test,
        WorldRepository world) => new(
        world,
        new EntityCommandGate(),
        new PlayerEventRepository(test.ConnectionString),
        new RealtimeBuffer(),
        null,
        new TurnStateRepository(test.ConnectionString));

    private static async Task<IResult> MountAsync(ModuleMountService service, string shipId, string moduleId)
    {
        var http = new DefaultHttpContext();
        http.Items["Player"] = Player;
        http.Request.Headers["Idempotency-Key"] = "mount-" + Guid.NewGuid().ToString("N");
        return await ModuleMountEndpoint.HandleMountAsync(
            http,
            new ModuleMountRequest { ShipEntityId = shipId, ModuleEntityId = moduleId },
            service);
    }

    private static async Task<IResult> UnmountAsync(ModuleMountService service, string moduleId)
    {
        var http = new DefaultHttpContext();
        http.Items["Player"] = Player;
        http.Request.Headers["Idempotency-Key"] = "unmount-" + Guid.NewGuid().ToString("N");
        return await ModuleMountEndpoint.HandleUnmountAsync(
            http,
            new ModuleUnmountRequest { ModuleEntityId = moduleId },
            service);
    }

    private static JsonElement Body(IResult result) =>
        JsonSerializer.SerializeToElement(
            Assert.IsAssignableFrom<IValueHttpResult>(result).Value, Json);

    [Fact]
    public async Task Mount_binds_module_within_range_and_writes_parent()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;
        var path = TempPath();
        try
        {
            var (world, _, _, _, _, _) = await SetupAsync(test, path);
            await world.BulkInsertAsync([
                Entity(30, EntityTemplates.ShipModule, 3000, 4000, controller: 1001,
                    slots: Slots((new LedgerId(212), 1))),
            ]);
            var service = Service(test, world);

            var result = await MountAsync(service, "10", "30");

            Assert.Equal(200, StatusOf(result));
            var body = Body(result);
            Assert.Equal("10", body.GetProperty("shipEntityId").GetString());
            Assert.Equal("30", body.GetProperty("moduleEntityId").GetString());
            Assert.Equal(1, body.GetProperty("mountedCount").GetInt32());
            Assert.Equal(6, body.GetProperty("maxSlots").GetInt32());
            var module = await world.GetEntityWithSlotsAsync(30, CancellationToken.None);
            Assert.Equal(10, module!.ParentEntityId);
            Assert.Equal(0, module.X);
            Assert.Equal(0, module.Y);
            var events = await new PlayerEventRepository(test.ConnectionString).GetForPlayerAsync(1001);
            Assert.Contains(events, item => item.Kind == "module_mount");
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task Mount_too_far_is_409_with_distance_and_no_coordinates()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;
        var path = TempPath();
        try
        {
            var (world, _, _, _, _, _) = await SetupAsync(test, path);
            await world.BulkInsertAsync([
                Entity(30, EntityTemplates.ShipModule, 0, 6000, controller: 1001),
            ]);
            var result = await MountAsync(Service(test, world), "10", "30");

            Assert.Equal(409, StatusOf(result));
            var body = Body(result);
            Assert.Equal("too_far_to_mount", body.GetProperty("code").GetString());
            Assert.Equal("6000", body.GetProperty("distance").GetString());
            Assert.Equal("5000", body.GetProperty("maxDistance").GetString());
            var raw = JsonSerializer.Serialize(
                Assert.IsAssignableFrom<IValueHttpResult>(result).Value, Json);
            Assert.DoesNotContain("\"x\":", raw);
            Assert.DoesNotContain("\"y\":", raw);
            Assert.DoesNotContain("targetX", raw);
            Assert.DoesNotContain("targetY", raw);
            var module = await world.GetEntityWithSlotsAsync(30, CancellationToken.None);
            Assert.Null(module!.ParentEntityId);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task Mount_rejects_wrong_types_foreign_module_and_slot_limit()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;
        var path = TempPath();
        try
        {
            var (world, _, _, _, _, _) = await SetupAsync(test, path);
            var records = new List<WorldEntityRecord>
            {
                Entity(31, EntityTemplates.ShipModule, 100, 0, controller: 1001),
                Entity(32, EntityTemplates.ShipModule, 100, 0, controller: 1001),
                Entity(33, EntityTemplates.ShipModule, 100, 0, controller: 1002),
            };
            for (var id = 40L; id <= 46; id++)
                records.Add(Entity(id, EntityTemplates.ShipModule, 100, 0, controller: 1001));
            await world.BulkInsertAsync(records);
            var service = Service(test, world);

            Assert.Equal(400, StatusOf(await MountAsync(service, "10", "10")));
            Assert.Equal(400, StatusOf(await MountAsync(service, "31", "32")));
            Assert.Equal(403, StatusOf(await MountAsync(service, "10", "33")));

            Assert.Equal(200, StatusOf(await MountAsync(service, "10", "31")));
            var already = await MountAsync(service, "10", "31");
            Assert.Equal(409, StatusOf(already));
            Assert.Equal("already_mounted", Body(already).GetProperty("code").GetString());

            foreach (var id in new[] { "32", "40", "41", "42", "43" })
                Assert.Equal(200, StatusOf(await MountAsync(service, "10", id)));
            var full = await MountAsync(service, "10", "44");
            Assert.Equal(409, StatusOf(full));
            Assert.Equal("mount_slots_full", Body(full).GetProperty("code").GetString());
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task Unmount_detaches_at_ship_position_and_sync_moves_module()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;
        var path = TempPath();
        try
        {
            var (world, _, _, _, _, _) = await SetupAsync(test, path);
            await world.BulkInsertAsync([
                Entity(30, EntityTemplates.ShipModule, 100, 200, controller: 1001),
            ]);
            var service = Service(test, world);
            Assert.Equal(200, StatusOf(await MountAsync(service, "10", "30")));

            await new NavigationRepository(test.ConnectionString)
                .UpdateShipPositionAsync(10, 777, 888, false);
            var synced = await world.SyncMountedModuleCoordsAsync(10, 777, 888);
            Assert.Equal([30L], synced);
            var moved = await world.GetEntityWithSlotsAsync(30, CancellationToken.None);
            Assert.Equal(777, moved!.X);
            Assert.Equal(888, moved.Y);

            var result = await UnmountAsync(service, "30");
            Assert.Equal(200, StatusOf(result));
            Assert.False(Body(result).GetProperty("mounted").GetBoolean());
            var detached = await world.GetEntityWithSlotsAsync(30, CancellationToken.None);
            Assert.Null(detached!.ParentEntityId);
            Assert.Equal(777, detached.X);
            Assert.Equal(888, detached.Y);

            var again = await UnmountAsync(service, "30");
            Assert.Equal(409, StatusOf(again));
            Assert.Equal("not_mounted", Body(again).GetProperty("code").GetString());
            var events = await new PlayerEventRepository(test.ConnectionString).GetForPlayerAsync(1001);
            Assert.Contains(events, item => item.Kind == "module_unmount");
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task Mounted_module_has_no_fake_stats_and_delegates_scan_and_mass()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;
        var path = TempPath();
        try
        {
            var (world, properties, stats, _, _, ledger) = await SetupAsync(test, path);
            var scan = properties.Add("Сканер", [new LedgerId(212)], "scan", null);
            await world.BulkInsertAsync([
                Entity(30, EntityTemplates.ShipModule, 100, 200, controller: 1001,
                    slots: Slots((new LedgerId(212), 1)), properties: [scan.Id]),
            ]);

            var moduleStats = await stats.GetShipStatsAsync(30);
            Assert.Equal(0, moduleStats.MaxSpeed);
            Assert.Equal(UInt128.Zero, moduleStats.TankCapacity);

            var before = await stats.GetShipStatsAsync(10);
            Assert.Equal(200, StatusOf(await MountAsync(Service(test, world), "10", "30")));
            var after = await stats.GetShipStatsAsync(10);
            Assert.Equal(before.TotalMass + new UInt128(0, 1), after.TotalMass);

            var interstellar = new InterstellarScanService(
                world, properties, stats,
                new ScannerCargoFuelService(world, properties, ledger, stats, null));
            var profile = await interstellar.GetProfileAsync(10);
            Assert.True(profile.HasProperty);
            Assert.True(profile.Available);
            Assert.Contains("Entity 30", profile.MountedModuleNames);
            var shipRoute = await interstellar.ResolveFuelRouteAsync(10, 10);
            Assert.Equal("cargo", shipRoute.ResourceSource);
            var moduleRoute = await interstellar.ResolveFuelRouteAsync(30, 10);
            Assert.Equal(10, moduleRoute.PayerEntityId);
            Assert.Equal("flagship_cargo", moduleRoute.ResourceSource);
            var info = await interstellar.GetScannerInfoAsync(30, 10);
            Assert.True(info.Available);
            Assert.Equal("flagship_cargo", info.ResourceSource);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public async Task Objects_contacts_and_own_blocks_expose_module_links()
    {
        await using var test = await PostgresLedgerTestContext.TryCreateAsync();
        if (test is null) return;
        var path = TempPath();
        try
        {
            var (world, properties, stats, profile, service, ledger) = await SetupAsync(test, path);
            var scan = properties.Add("Сканер", [new LedgerId(212)], "scan", null);
            await world.BulkInsertAsync([
                Entity(30, EntityTemplates.ShipModule, 100, 200, controller: 1001,
                    slots: Slots((new LedgerId(212), 1)), properties: [scan.Id]),
            ]);
            var looseSnapshot = await SnapshotAsync(test, world, properties, stats, profile, ledger);
            Assert.Contains(looseSnapshot.Contacts, contact => contact.EntityId == "30");
            Assert.Equal(200, StatusOf(await MountAsync(Service(test, world), "10", "30")));

            var owned = await world.GetOwnedEntitiesAsync(1001, 10);
            var mounted = await world.GetMountedModulesByParentsAsync([10L]);
            var parentNames = await world.GetDisplayNamesByIdsAsync([10L]);
            var objects = ObjectsEndpoint.Describe(
                owned, 1001, 10, properties.Catalog(), Codec, null, null, mounted, parentNames);
            var shipObject = objects.Single(item => item.Id == "10");
            Assert.Contains("scan", shipObject.Mechanics);
            Assert.Equal("30", Assert.Single(shipObject.MountedModules).Id);
            Assert.Contains("scan", shipObject.MountedModules[0].Mechanics);
            var moduleObject = objects.Single(item => item.Id == "30");
            Assert.Equal("10", moduleObject.ParentEntityId);
            Assert.Equal("Entity 10", moduleObject.ParentName);

            var nav = new NavigationRepository(test.ConnectionString);
            var antenna = new AntennaRepository(test.ConnectionString);
            var discovery = new PlayerDiscoveryRepository(test.ConnectionString);
            var http = new DefaultHttpContext();
            http.Items["Player"] = Player;
            var moduleCard = await RadarContactEndpoint.HandleAsync(
                http, "30", "10", world, discovery, nav, new RadarOptions(), Codec,
                stats, profile, ledger, properties, antenna);
            Assert.Equal(200, StatusOf(moduleCard));
            var moduleDetails = Assert.IsType<RadarContactDetailsDto>(
                Assert.IsAssignableFrom<IValueHttpResult>(moduleCard).Value);
            Assert.Null(moduleDetails.Fuel);
            Assert.Null(moduleDetails.Cargo);
            Assert.Equal("10", moduleDetails.MountedOnEntityId);
            Assert.Equal("Entity 10", moduleDetails.MountedOnName);
            var shipCard = await RadarContactEndpoint.HandleAsync(
                http, "10", "10", world, discovery, nav, new RadarOptions(), Codec,
                stats, profile, ledger, properties, antenna);
            Assert.Equal(200, StatusOf(shipCard));
            var shipDetails = Assert.IsType<RadarContactDetailsDto>(
                Assert.IsAssignableFrom<IValueHttpResult>(shipCard).Value);
            Assert.NotNull(shipDetails.Fuel);
            var mountedBlock = Assert.Single(shipDetails.MountedModules!);
            Assert.Equal("30", mountedBlock.Id);
            Assert.Equal("1", mountedBlock.Mass);
            Assert.Contains("scan", mountedBlock.Mechanics);

            var snapshot = await SnapshotAsync(test, world, properties, stats, profile, ledger);
            Assert.DoesNotContain(snapshot.Contacts, contact => contact.EntityId == "30");
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
