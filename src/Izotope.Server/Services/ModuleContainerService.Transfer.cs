using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Simulation;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;

namespace Izotope.Server.Services;

public sealed partial class ModuleContainerService
{
    public async Task<TransferResult> TransferPublicAsync(
        AuthenticatedPlayer player,
        long observerId,
        long containerId,
        string action,
        string ledgerIdRaw,
        string amountRaw,
        string idempotencyKey,
        CancellationToken ct = default)
    {
        if (_world == null || _ledger == null || _properties == null)
            return new TransferResult(503, "Сервис контейнеров недоступен.");
        if (observerId <= 0 || containerId <= 0 || observerId == containerId)
            return new TransferResult(400, "Некорректная пара корабль/контейнер.", "invalid_module");
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            return new TransferResult(400, "Нужен Idempotency-Key.");
        var normalizedAction = action?.Trim().ToLowerInvariant() ?? "";
        if (normalizedAction is not ("take" or "put"))
            return new TransferResult(400, "action: ожидается take или put.", "invalid_action");
        if (!TryParseLedger(ledgerIdRaw, out var ledger))
            return new TransferResult(400, "ledgerId: неизвестный LedgerId.", "invalid_ledger");
        if (!TryParseAmount(amountRaw, out var amount))
            return new TransferResult(400, "amount: нужно положительное целое.", "invalid_amount");

        var firstId = Math.Min(observerId, containerId);
        var secondId = Math.Max(observerId, containerId);
        using var firstLease = _gate != null ? await _gate.AcquireAsync(firstId, ct) : null;
        using var secondLease = _gate != null && secondId != firstId
            ? await _gate.AcquireAsync(secondId, ct)
            : null;

        var observer = await _world.GetEntityWithSlotsAsync(observerId, ct);
        if (observer == null)
            return new TransferResult(404, "Корабль не найден.");
        if (!OwnedEntityRules.HasAccess(observer, observerId, player))
            return new TransferResult(403, "Нет доступа к сущности.", "forbidden");
        var catalog = Catalog();
        if (!HasReader(Attached(observer, catalog), CargoCapacity.Key))
            return new TransferResult(400, "У корабля нет свойства cargo.", "no_cargo");

        var container = await _world.GetEntityWithSlotsAsync(containerId, ct);
        if (container == null)
            return new TransferResult(404, "Контейнер не найден.");
        if (!string.Equals(container.TemplateName, EntityTemplates.ShipModule, StringComparison.Ordinal)
            || !ContainerAccessRules.IsPublicContainer(container.TemplateName, container.State))
            return new TransferResult(403, "Контейнер не является публичным.", "forbidden");
        if (!HasReader(Attached(container, catalog), CargoCapacity.Key))
            return new TransferResult(409, "У контейнера нет трюма.", "no_cargo");

        var (observerX, observerY) = await CurrentCoordsAsync(observer, ct);
        if (!ModuleMountMath.IsWithinMountRange(
                observerX, observerY, container.X, container.Y,
                ContainerAccessRules.DefaultInteractionRadius))
        {
            var distance = ModuleMountMath.ComputeDistance(observerX, observerY, container.X, container.Y);
            return new TransferResult(
                409, "Контейнер слишком далеко.", "too_far",
                ShipId: observerId, ContainerId: containerId,
                Distance: distance.ToString(System.Globalization.CultureInfo.InvariantCulture),
                MaxDistance: ContainerAccessRules.DefaultInteractionRadius.ToString(
                    System.Globalization.CultureInfo.InvariantCulture));
        }

        var observerInfo = await LoadStacksAsync(observer, catalog, ct);
        var containerInfo = await LoadStacksAsync(container, catalog, ct);
        EntityId fromEid;
        EntityId toEid;
        if (normalizedAction == "take")
        {
            var available = FreeAmount(containerInfo, ledger);
            if (available < amount)
            {
                return new TransferResult(
                    409, "В контейнере недостаточно вещества.", "insufficient_container",
                    ShipId: observerId, ContainerId: containerId,
                    Need: amount.ToString(), Available: available.ToString());
            }
            UInt128 newShipUsed;
            if (!TryAdd(observerInfo.Used, amount, out newShipUsed)
                || newShipUsed > observerInfo.Capacity)
            {
                return new TransferResult(
                    409, "Трюм корабля переполнится.", "ship_cargo_full",
                    ShipId: observerId, ContainerId: containerId,
                    Need: amount.ToString(),
                    Free: FreeText(observerInfo.Used, observerInfo.Capacity));
            }
            fromEid = new EntityId((ulong)containerId);
            toEid = new EntityId((ulong)observerId);
        }
        else
        {
            var available = FreeAmount(observerInfo, ledger);
            if (available < amount)
            {
                return new TransferResult(
                    409, "Недостаточно свободного груза в трюме корабля.", "insufficient_cargo",
                    ShipId: observerId, ContainerId: containerId,
                    Need: amount.ToString(), Available: available.ToString());
            }
            UInt128 newContainerUsed;
            if (!TryAdd(containerInfo.Used, amount, out newContainerUsed)
                || newContainerUsed > containerInfo.Capacity)
            {
                return new TransferResult(
                    409, "Трюм контейнера переполнится.", "container_capacity_exceeded",
                    ShipId: observerId, ContainerId: containerId,
                    Need: amount.ToString(),
                    Free: FreeText(containerInfo.Used, containerInfo.Capacity));
            }
            fromEid = new EntityId((ulong)observerId);
            toEid = new EntityId((ulong)containerId);
        }

        await _ledger.CreateAccountAsync(toEid, ledger);
        var key = $"container:transfer:{player.PlayerId}:{idempotencyKey.Trim()}";
        await _ledger.TransferBatchLinkedAsync(
        [
            (
                AccountId.From(fromEid, ledger),
                AccountId.From(toEid, ledger),
                new QuantumMass(amount),
                DeterministicTransferId.FromKey(key, 0)),
        ]);
        await EmitCargoDeltaAsync(
            observerId,
            [(ledger, amount, fromEid, toEid)],
            "container_transfer",
            ct);

        var newObserverInfo = await LoadStacksAsync(observer, catalog, ct);
        var newContainerInfo = await LoadStacksAsync(container, catalog, ct);
        return new TransferResult(
            200,
            ShipId: observerId,
            ContainerId: containerId,
            Action: normalizedAction,
            LedgerId: ledger.Value,
            Amount: amount,
            ContainerUsed: newContainerInfo.Used,
            ContainerCapacity: newContainerInfo.Capacity,
            ShipUsed: newObserverInfo.Used,
            ShipCapacity: newObserverInfo.Capacity,
            ShipOverCapacity: newObserverInfo.Used > newObserverInfo.Capacity);
    }
}
