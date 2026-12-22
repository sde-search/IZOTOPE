using System.Globalization;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Izotope.Server.Realtime;

namespace Izotope.Server.Services;

/// <summary>
/// Монтаж и демонтаж ShipModule на корабль-носитель: parent_entity_id,
/// синхронизация координат, лимит слотов, дистанция и события.
/// </summary>
public sealed class ModuleMountService
{
    private readonly WorldRepository? _world;
    private readonly EntityCommandGate? _gate;
    private readonly PlayerEventRepository? _events;
    private readonly IRealtimeBuffer? _realtime;
    private readonly SpatialGrid? _grid;
    private readonly TurnStateRepository? _turns;

    public ModuleMountService(
        WorldRepository? world = null,
        EntityCommandGate? gate = null,
        PlayerEventRepository? events = null,
        IRealtimeBuffer? realtime = null,
        SpatialGrid? grid = null,
        TurnStateRepository? turns = null)
    {
        _world = world;
        _gate = gate;
        _events = events;
        _realtime = realtime;
        _grid = grid;
        _turns = turns;
    }

    public sealed record MountResult(
        int StatusCode,
        string? Error = null,
        string? Code = null,
        long ShipId = 0,
        string ShipName = "",
        long ModuleId = 0,
        string ModuleName = "",
        int MountedCount = 0,
        int MaxSlots = 0,
        string? Distance = null,
        string? MaxDistance = null);

    public sealed record UnmountResult(
        int StatusCode,
        string? Error = null,
        string? Code = null,
        long ShipId = 0,
        long ModuleId = 0,
        string ModuleName = "");

    public async Task<MountResult> MountAsync(
        AuthenticatedPlayer player,
        long shipId,
        long moduleId,
        CancellationToken ct = default)
    {
        if (_world == null)
            return new MountResult(503, "PostgreSQL не подключён");
        if (shipId <= 0 || moduleId <= 0 || shipId == moduleId)
            return new MountResult(400, "Некорректная пара корабль/модуль.", "invalid_module");

        var initial = await ValidateAsync(player, shipId, moduleId, ct);
        if (initial != null)
            return initial;

        var firstId = Math.Min(shipId, moduleId);
        var secondId = Math.Max(shipId, moduleId);
        using var firstLease = _gate != null ? await _gate.AcquireAsync(firstId, ct) : null;
        using var secondLease = _gate != null ? await _gate.AcquireAsync(secondId, ct) : null;

        var invalid = await ValidateAsync(player, shipId, moduleId, ct);
        if (invalid != null)
            return invalid;

        var ship = (await _world.GetEntityWithSlotsAsync(shipId, ct))!;
        var module = (await _world.GetEntityWithSlotsAsync(moduleId, ct))!;
        if (module.ParentEntityId != null)
            return new MountResult(409, "Модуль уже смонтирован на корабль.", "already_mounted");

        var mounted = await _world.GetMountedModulesAsync(shipId, ct);
        if (mounted.Count >= ModuleMountMath.MaxMountedModulesPerShip)
            return new MountResult(
                409,
                $"На корабле уже максимум модулей ({ModuleMountMath.MaxMountedModulesPerShip}).",
                "mount_slots_full");

        var distance = ModuleMountMath.ComputeDistance(ship.X, ship.Y, module.X, module.Y);
        if (!ModuleMountMath.IsWithinMountRange(
                ship.X, ship.Y, module.X, module.Y, ModuleMountMath.DefaultMountRadius))
        {
            return new MountResult(
                409,
                "Модуль слишком далеко от корабля для монтажа.",
                "too_far_to_mount",
                Distance: distance.ToString(CultureInfo.InvariantCulture),
                MaxDistance: ModuleMountMath.DefaultMountRadius.ToString(CultureInfo.InvariantCulture));
        }

        if (!await _world.SetParentAndCoordsAsync(moduleId, shipId, ship.X, ship.Y, ct))
            return new MountResult(404, "Модуль не найден.");

        _grid?.Upsert(moduleId, ship.X, ship.Y, EntityTemplates.ShipModule);
        var shipName = NameOf(ship);
        var moduleName = NameOf(module);
        var turn = _turns != null ? await _turns.GetCurrentTurnAsync(ct) : 0;

        if (_events != null)
        {
            await _events.AppendAsync(
                player.PlayerId,
                turn,
                "module_mount",
                $"Модуль «{moduleName}» установлен на корабль «{shipName}».",
                ct);
        }

        EnqueueLifecycle(moduleId, shipId, "module_mount", turn, moduleName);
        return new MountResult(
            200,
            ShipId: shipId,
            ShipName: shipName,
            ModuleId: moduleId,
            ModuleName: moduleName,
            MountedCount: mounted.Count + 1,
            MaxSlots: ModuleMountMath.MaxMountedModulesPerShip);
    }

    public async Task<UnmountResult> UnmountAsync(
        AuthenticatedPlayer player,
        long moduleId,
        CancellationToken ct = default)
    {
        if (_world == null)
            return new UnmountResult(503, "PostgreSQL не подключён");
        if (moduleId <= 0)
            return new UnmountResult(400, "moduleEntityId: нужен EntityId строкой.", "invalid_module");

        var initial = await _world.GetEntityWithSlotsAsync(moduleId, ct);
        if (initial == null)
            return new UnmountResult(404, "Модуль не найден.");
        if (!OwnedEntityRules.HasAccess(initial, moduleId, player))
            return new UnmountResult(403, "Нет доступа к сущности.", "forbidden");
        if (!string.Equals(initial.TemplateName, EntityTemplates.ShipModule, StringComparison.Ordinal))
            return new UnmountResult(400, "Снимать можно только ShipModule.", "invalid_module");
        if (initial.ParentEntityId == null)
            return new UnmountResult(409, "Модуль не смонтирован.", "not_mounted");

        var parentId = initial.ParentEntityId.Value;
        var firstId = Math.Min(moduleId, parentId);
        var secondId = Math.Max(moduleId, parentId);
        using var firstLease = _gate != null ? await _gate.AcquireAsync(firstId, ct) : null;
        using var secondLease = _gate != null ? await _gate.AcquireAsync(secondId, ct) : null;

        var module = await _world.GetEntityWithSlotsAsync(moduleId, ct);
        if (module == null)
            return new UnmountResult(404, "Модуль не найден.");
        if (!OwnedEntityRules.HasAccess(module, moduleId, player))
            return new UnmountResult(403, "Нет доступа к сущности.", "forbidden");
        if (!string.Equals(module.TemplateName, EntityTemplates.ShipModule, StringComparison.Ordinal))
            return new UnmountResult(400, "Снимать можно только ShipModule.", "invalid_module");
        if (module.ParentEntityId == null)
            return new UnmountResult(409, "Модуль не смонтирован.", "not_mounted");

        var ship = await _world.GetEntityWithSlotsAsync(module.ParentEntityId.Value, ct);
        if (ship == null)
            return new UnmountResult(404, "Корабль-носитель не найден.");
        if (!OwnedEntityRules.HasAccess(ship, ship.Id, player))
            return new UnmountResult(403, "Нет доступа к сущности.", "forbidden");

        if (!await _world.SetParentAndCoordsAsync(moduleId, null, ship.X, ship.Y, ct))
            return new UnmountResult(404, "Модуль не найден.");

        _grid?.Upsert(moduleId, ship.X, ship.Y, EntityTemplates.ShipModule);
        var moduleName = NameOf(module);
        var turn = _turns != null ? await _turns.GetCurrentTurnAsync(ct) : 0;
        if (_events != null)
        {
            await _events.AppendAsync(
                player.PlayerId,
                turn,
                "module_unmount",
                $"Модуль «{moduleName}» снят с корабля «{NameOf(ship)}».",
                ct);
        }

        EnqueueLifecycle(moduleId, ship.Id, "module_unmount", turn, moduleName);
        return new UnmountResult(200, ShipId: ship.Id, ModuleId: moduleId, ModuleName: moduleName);
    }

    private async Task<MountResult?> ValidateAsync(
        AuthenticatedPlayer player,
        long shipId,
        long moduleId,
        CancellationToken ct)
    {
        var ship = await _world!.GetEntityWithSlotsAsync(shipId, ct);
        if (ship == null)
            return new MountResult(404, "Корабль не найден.");
        if (!OwnedEntityRules.HasAccess(ship, shipId, player))
            return new MountResult(403, "Нет доступа к сущности.", "forbidden");
        var module = await _world.GetEntityWithSlotsAsync(moduleId, ct);
        if (module == null)
            return new MountResult(404, "Модуль не найден.");
        if (!OwnedEntityRules.HasAccess(module, moduleId, player))
            return new MountResult(403, "Нет доступа к сущности.", "forbidden");
        if (!EntityTemplates.HasCapability(ship.TemplateName, EntityCapabilities.CanMove))
            return new MountResult(400, "Носитель должен быть кораблём.", "invalid_carrier");
        if (!string.Equals(module.TemplateName, EntityTemplates.ShipModule, StringComparison.Ordinal))
            return new MountResult(400, "Устанавливать можно только ShipModule.", "invalid_module");
        return null;
    }

    private void EnqueueLifecycle(long moduleId, long shipId, string action, long turn, string moduleName)
    {
        if (_realtime == null)
            return;
        var payload = new LifecyclePayload
        {
            EntityId = moduleId.ToString(CultureInfo.InvariantCulture),
            Action = action,
            Turn = turn,
            DisplayName = moduleName,
            ParentEntityId = action == "module_unmount" ? null : shipId.ToString(CultureInfo.InvariantCulture),
        };
        _realtime.Enqueue(
            RealtimeStreams.Entity(moduleId),
            turn,
            RealtimeEventTypes.EntityLifecycle,
            payload);
        _realtime.Enqueue(
            RealtimeStreams.Entity(shipId),
            turn,
            RealtimeEventTypes.EntityLifecycle,
            payload);
    }

    private static string NameOf(WorldEntityRecord entity) =>
        string.IsNullOrWhiteSpace(entity.DisplayName)
            ? entity.Id.ToString(CultureInfo.InvariantCulture)
            : entity.DisplayName.Trim();
}
