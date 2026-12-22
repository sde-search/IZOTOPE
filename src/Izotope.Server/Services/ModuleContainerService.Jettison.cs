using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;

namespace Izotope.Server.Services;

public sealed partial class ModuleContainerService
{
    public async Task<JettisonResult> JettisonAsync(
        AuthenticatedPlayer player,
        long shipId,
        long containerId,
        IReadOnlyList<JettisonItem>? items,
        string idempotencyKey,
        CancellationToken ct = default)
    {
        if (_world == null || _ledger == null || _properties == null)
            return new JettisonResult(503, "Сервис контейнеров недоступен.");
        if (shipId <= 0 || containerId <= 0 || shipId == containerId)
            return new JettisonResult(400, "Некорректная пара корабль/контейнер.", "invalid_module");
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            return new JettisonResult(400, "Нужен Idempotency-Key.");

        var parsed = new List<(LedgerId Ledger, UInt128 Amount)>();
        var seen = new HashSet<LedgerId>();
        foreach (var item in items ?? [])
        {
            if (!TryParseLedger(item.LedgerId, out var ledger))
                return new JettisonResult(400, "ledgerId: неизвестный LedgerId.", "invalid_ledger");
            if (!TryParseAmount(item.Amount, out var amount))
                return new JettisonResult(400, "amount: нужно положительное целое.", "invalid_amount");
            if (!seen.Add(ledger))
                return new JettisonResult(400, "Дубль вещества в списке сброса.", "duplicate_ledger");
            parsed.Add((ledger, amount));
        }

        var firstId = Math.Min(shipId, containerId);
        var secondId = Math.Max(shipId, containerId);
        using var firstLease = _gate != null ? await _gate.AcquireAsync(firstId, ct) : null;
        using var secondLease = _gate != null && secondId != firstId
            ? await _gate.AcquireAsync(secondId, ct)
            : null;

        var ship = await _world.GetEntityWithSlotsAsync(shipId, ct);
        if (ship == null)
            return new JettisonResult(404, "Корабль не найден.");
        if (!OwnedEntityRules.HasAccess(ship, shipId, player))
            return new JettisonResult(403, "Нет доступа к сущности.", "forbidden");
        var catalog = Catalog();
        if (!HasReader(Attached(ship, catalog), CargoCapacity.Key))
            return new JettisonResult(400, "У корабля нет свойства cargo.", "invalid_carrier");

        var container = await _world.GetEntityWithSlotsAsync(containerId, ct);
        if (container == null)
            return new JettisonResult(404, "Контейнер не найден.");
        if (container.ControllerPlayerId != null && container.ControllerPlayerId != player.PlayerId)
            return new JettisonResult(403, "Нет доступа к сущности.", "forbidden");
        if (!string.Equals(container.TemplateName, EntityTemplates.ShipModule, StringComparison.Ordinal))
            return new JettisonResult(400, "Сбрасывать можно только ShipModule.", "invalid_module");
        if (!HasReader(Attached(container, catalog), CargoCapacity.Key))
            return new JettisonResult(400, "У контейнера нет свойства cargo.", "invalid_module");
        if (!OwnedEntityRules.HasAccess(container, containerId, player)
            && container.ParentEntityId != shipId)
            return new JettisonResult(403, "Нет доступа к сущности.", "forbidden");
        if (ContainerAccessRules.IsPublicContainer(container.TemplateName, container.State))
            return new JettisonResult(409, "Контейнер уже публичный.", "already_public");

        var (shipX, shipY) = await CurrentCoordsAsync(ship, ct);
        if (container.ParentEntityId != null && container.ParentEntityId != shipId)
            return new JettisonResult(409, "Контейнер смонтирован на другой корабль.", "mounted_elsewhere");
        if (container.ParentEntityId == null
            && !ModuleMountMath.IsWithinMountRange(
                shipX, shipY, container.X, container.Y, ContainerAccessRules.DefaultInteractionRadius))
        {
            var distance = ModuleMountMath.ComputeDistance(shipX, shipY, container.X, container.Y);
            return new JettisonResult(
                409, "Контейнер слишком далеко от корабля.", "too_far",
                Distance: distance.ToString(System.Globalization.CultureInfo.InvariantCulture),
                MaxDistance: ContainerAccessRules.DefaultInteractionRadius.ToString(
                    System.Globalization.CultureInfo.InvariantCulture));
        }

        var shipInfo = await LoadStacksAsync(ship, catalog, ct);
        var containerInfo = await LoadStacksAsync(container, catalog, ct);
        var total = UInt128.Zero;
        foreach (var (ledger, amount) in parsed)
        {
            var available = FreeAmount(shipInfo, ledger);
            if (available < amount)
            {
                return new JettisonResult(
                    409, "Недостаточно свободного груза в трюме корабля.", "insufficient_cargo",
                    ShipId: shipId, ContainerId: containerId,
                    Need: amount.ToString(), Available: available.ToString());
            }
            if (!TryAdd(total, amount, out total))
                return new JettisonResult(
                    409, "Трюм контейнера переполнится.", "container_capacity_exceeded",
                    ShipId: shipId, ContainerId: containerId,
                    Need: UInt128.MaxValue.ToString(),
                    Free: FreeText(containerInfo.Used, containerInfo.Capacity));
        }
        UInt128 newContainerUsed;
        if (!TryAdd(containerInfo.Used, total, out newContainerUsed)
            || newContainerUsed > containerInfo.Capacity)
        {
            return new JettisonResult(
                409, "Трюм контейнера переполнится.", "container_capacity_exceeded",
                ShipId: shipId, ContainerId: containerId,
                Need: total.ToString(),
                Free: FreeText(containerInfo.Used, containerInfo.Capacity));
        }

        var point = await FindFreePointAsync(shipId, containerId, shipX, shipY, ct);
        if (point == null)
        {
            return new JettisonResult(409, "Нет свободной точки рядом с кораблём.", "no_free_point",
                ShipId: shipId, ContainerId: containerId);
        }

        var turn = _turns != null ? await _turns.GetCurrentTurnAsync(ct) : 0;
        var shipEid = new EntityId((ulong)shipId);
        var containerEid = new EntityId((ulong)containerId);
        var sorted = parsed.OrderBy(item => item.Ledger.Value).ToList();
        if (sorted.Count > 0)
        {
            foreach (var (ledger, _) in sorted)
                await _ledger.CreateAccountAsync(containerEid, ledger);
            var key = $"container:jettison:{player.PlayerId}:{idempotencyKey.Trim()}";
            var batch = sorted
                .Select((item, index) => (
                    AccountId.From(shipEid, item.Ledger),
                    AccountId.From(containerEid, item.Ledger),
                    new QuantumMass(item.Amount),
                    DeterministicTransferId.FromKey(key, (uint)index)))
                .ToList();
            await _ledger.TransferBatchLinkedAsync(batch);
        }

        var marker = ContainerAccessRules.SerializePublicState(player.PlayerId, turn);
        if (!await _world.ReleaseAsPublicContainerAsync(containerId, point.Value.X, point.Value.Y, marker, ct))
        {
            if (sorted.Count > 0)
            {
                var rollbackKey = $"container:jettison-rollback:{player.PlayerId}:{idempotencyKey.Trim()}";
                var rollback = sorted
                    .Select((item, index) => (
                        AccountId.From(containerEid, item.Ledger),
                        AccountId.From(shipEid, item.Ledger),
                        new QuantumMass(item.Amount),
                        DeterministicTransferId.FromKey(rollbackKey, (uint)index)))
                    .ToList();
                await _ledger.TransferBatchLinkedAsync(rollback);
            }
            return new JettisonResult(404, "Контейнер не найден.");
        }

        await _world.TryAnchorNearPlanetAsync(containerId, point.Value.X, point.Value.Y, ct);
        _grid?.Upsert(containerId, point.Value.X, point.Value.Y, EntityTemplates.ShipModule);
        var containerName = NameOf(container);
        var glyph = _codec?.EncodeStable(point.Value.X, point.Value.Y) ?? "";
        if (_discovery != null && glyph.Length > 0)
        {
            await _discovery.RecordIfStaticAsync(
                player.PlayerId, containerId, EntityTemplates.ShipModule,
                point.Value.X, point.Value.Y, glyph, containerName, null,
                DateTimeOffset.UtcNow, ct: ct, compositionRevealed: true);
        }
        if (_events != null)
        {
            await _events.AppendAsync(
                player.PlayerId, turn, "container_jettison",
                $"Контейнер «{containerName}» сброшен в космос и открыт для всех игроков.", ct);
        }

        var transfers = sorted
            .Select(item => (item.Ledger, item.Amount, shipEid, containerEid))
            .ToList();
        await EmitCargoDeltaAsync(shipId, transfers, "container_jettison", ct);

        var newShipInfo = await LoadStacksAsync(ship, catalog, ct);
        var newContainerInfo = await LoadStacksAsync(container, catalog, ct);
        return new JettisonResult(
            200,
            ShipId: shipId,
            ContainerId: containerId,
            ContainerName: containerName,
            Glyph: glyph,
            Transferred: TransferredLines(sorted),
            ContainerUsed: newContainerInfo.Used,
            ContainerCapacity: newContainerInfo.Capacity,
            ShipUsed: newShipInfo.Used,
            ShipOverCapacity: newShipInfo.Used > newShipInfo.Capacity);
    }
}
