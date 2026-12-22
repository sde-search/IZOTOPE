using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Server.Features.Mechanics.Disintegration;
using Izotope.Server.Models;
using Izotope.Server.Realtime;

namespace Izotope.Server.Services;

public sealed partial class DisintegrationService
{
    /// <summary>POST /api/mechanics/disintegration/start: ставит заказ на переработку сырья.</summary>
    public async Task<Outcome> StartAsync(
        AuthenticatedPlayer player,
        long requestedId,
        UInt128? requestedAmount,
        long? preferredSourceId,
        CancellationToken ct = default)
    {
        if (_world == null || _properties == null || _ledger == null)
            return new Outcome(503, "PostgreSQL или леджер не подключён");
        var requested = await _world.GetEntityWithSlotsAsync(requestedId, ct);
        if (requested == null)
            return new Outcome(404, "Сущность не найдена.");
        if (!OwnedEntityRules.HasAccess(requested, requestedId, player))
            return new Outcome(403, "Нет доступа к сущности.", "forbidden");

        var catalog = Catalog();
        var initialDevice = await ResolveDeviceAsync(requested, catalog, ct);
        if (initialDevice.Device == null || initialDevice.Property == null)
            return new Outcome(409, "У сущности нет свойства механики disintegration.", "no_property");
        if (_mechanics != null && _mechanics.Find(DisintegrationRules.Key) == null)
            return new Outcome(409, "Механика disintegration не зарегистрирована.", "no_mechanic");
        var initialSettings = DisintegrationSettings.From(initialDevice.Property.Parameters);
        var initialSource = await FindSourceAsync(
            requested, initialDevice.Device, initialDevice.Mode, initialSettings,
            catalog, player, preferredSourceId, ct);
        if (initialSource.Source == null || initialSource.Reason != null)
            return MapSourceError(initialSource.Reason);

        var deviceId = initialDevice.Device.Id;
        var sourceId = initialSource.Source.Id;
        var leaseIds = new[] { deviceId, sourceId }.Distinct().OrderBy(id => id).ToList();
        var leases = new List<IDisposable>();
        try
        {
            if (_gate != null)
            {
                foreach (var id in leaseIds)
                    leases.Add(await _gate.AcquireAsync(id, ct));
            }

            requested = await _world.GetEntityWithSlotsAsync(requestedId, ct);
            if (requested == null)
                return new Outcome(404, "Сущность не найдена.");
            if (!OwnedEntityRules.HasAccess(requested, requestedId, player))
                return new Outcome(403, "Нет доступа к сущности.", "forbidden");

            var deviceRes = await ResolveDeviceAsync(requested, catalog, ct);
            var device = deviceRes.Device;
            var property = deviceRes.Property;
            if (device == null || property == null)
                return new Outcome(409, "У сущности нет свойства механики disintegration.", "no_property");
            if (device.Id != deviceId)
                return new Outcome(409, "Устройство изменилось, повторите команду.", "state_changed");
            var paramErrors = DisintegrationSettings.Validate(property.Parameters);
            if (paramErrors.Count > 0)
                return new Outcome(409, "Некорректные параметры механики: " + paramErrors[0], "invalid_parameters");
            var settings = DisintegrationSettings.From(property.Parameters);
            var found = await FindSourceAsync(
                requested, device, deviceRes.Mode, settings, catalog, player, preferredSourceId, ct);
            if (found.Source == null || found.Reason != null)
                return MapSourceError(found.Reason);
            if (found.Source.Id != sourceId)
                return new Outcome(409, "Источник изменился, повторите команду.", "state_changed");
            var source = found.Source;
            if (!DisintegrationRules.HasReader(
                    DisintegrationRules.Attached(source, catalog), CargoCapacity.Key))
                return new Outcome(409, "У источника нет свойства cargo.", "no_cargo");

            var state = DisintegrationStateJson.Parse(
                MechanicContextBuilder.ReadState(device.State, DisintegrationRules.Key));
            if (state.Order != null)
                return new Outcome(409, "Расщепление уже запущено.", "already_started");

            var balances = await BalancesAsync(source.Id, ct);
            var input = DisintegrationRules.FreeInput(
                source, new LedgerId(settings.InputSubstance), balances, catalog);
            if (input.Available == UInt128.Zero)
                return new Outcome(409, "В источнике нет свободного шлака.", "no_input");
            var amount = requestedAmount ?? input.Available;
            if (amount == UInt128.Zero)
                return new Outcome(409, "Сумма должна быть больше нуля.", "no_input");
            if (amount > input.Available)
            {
                return new Outcome(
                    409,
                    $"Недостаточно сырья: нужно {amount}, доступно {input.Available}.",
                    "insufficient_input");
            }

            var turn = _turns != null ? await _turns.GetCurrentTurnAsync(ct) : 0;
            state.Order = new DisintegrationOrder
            {
                SourceEntityId = source.Id,
                Initial = amount.ToString(CultureInfo.InvariantCulture),
                Remaining = amount.ToString(CultureInfo.InvariantCulture),
                StartedTurn = turn,
                LastTickTurn = turn,
                RateRemainder = 0,
                PauseReason = null,
            };
            await _world.UpdateMechanicStateAsync(
                device.Id, DisintegrationRules.Key, DisintegrationStateJson.Serialize(state), ct);
            _tracker?.Add(device.Id, ActiveFlags.Disintegration);
            if (_events != null)
            {
                await _events.AppendAsync(
                    player.PlayerId,
                    turn,
                    "disintegration_start",
                    $"Расщепление запущено: {amount} "
                    + $"{SubstanceNames.GetName(new LedgerId(settings.InputSubstance))}.",
                    ct);
            }
            EnqueueUpdated(device.Id, turn, "started");
            if (requestedId != device.Id)
                EnqueueUpdated(requestedId, turn, "started");

            var fresh = await _world.GetEntityWithSlotsAsync(requestedId, ct);
            if (fresh == null)
                return new Outcome(404, "Сущность не найдена.");
            var status = await BuildStatusAsync(fresh, catalog, preferredSourceId, player, ct);
            return new Outcome(200, Status: status);
        }
        finally
        {
            for (var i = leases.Count - 1; i >= 0; i--)
                leases[i].Dispose();
        }
    }

    /// <summary>POST /api/mechanics/disintegration/stop: снимает активный заказ.</summary>
    public async Task<Outcome> StopAsync(
        AuthenticatedPlayer player,
        long requestedId,
        CancellationToken ct = default)
    {
        if (_world == null || _properties == null)
            return new Outcome(503, "PostgreSQL не подключён");
        var requested = await _world.GetEntityWithSlotsAsync(requestedId, ct);
        if (requested == null)
            return new Outcome(404, "Сущность не найдена.");
        if (!OwnedEntityRules.HasAccess(requested, requestedId, player))
            return new Outcome(403, "Нет доступа к сущности.", "forbidden");
        var catalog = Catalog();
        var initial = await ResolveDeviceAsync(requested, catalog, ct);
        if (initial.Device == null)
            return new Outcome(409, "У сущности нет свойства механики disintegration.", "no_property");
        var deviceId = initial.Device.Id;
        using var lease = _gate != null ? await _gate.AcquireAsync(deviceId, ct) : null;

        requested = await _world.GetEntityWithSlotsAsync(requestedId, ct);
        if (requested == null)
            return new Outcome(404, "Сущность не найдена.");
        if (!OwnedEntityRules.HasAccess(requested, requestedId, player))
            return new Outcome(403, "Нет доступа к сущности.", "forbidden");
        var deviceRes = await ResolveDeviceAsync(requested, catalog, ct);
        var device = deviceRes.Device;
        if (device == null)
            return new Outcome(409, "У сущности нет свойства механики disintegration.", "no_property");
        if (device.Id != deviceId)
            return new Outcome(409, "Устройство изменилось, повторите команду.", "state_changed");
        var state = DisintegrationStateJson.Parse(
            MechanicContextBuilder.ReadState(device.State, DisintegrationRules.Key));
        if (state.Order == null)
            return new Outcome(409, "Расщепление не запущено.", "not_started");
        state.Order = null;
        await _world.UpdateMechanicStateAsync(
            device.Id, DisintegrationRules.Key, DisintegrationStateJson.Serialize(state), ct);
        _tracker?.Remove(device.Id, ActiveFlags.Disintegration);
        var turn = _turns != null ? await _turns.GetCurrentTurnAsync(ct) : 0;
        if (_events != null)
        {
            await _events.AppendAsync(
                player.PlayerId, turn, "disintegration_stop", "Расщепление остановлено.", ct);
        }
        EnqueueUpdated(device.Id, turn, "stopped");
        if (requestedId != device.Id)
            EnqueueUpdated(requestedId, turn, "stopped");
        var fresh = await _world.GetEntityWithSlotsAsync(requestedId, ct);
        if (fresh == null)
            return new Outcome(404, "Сущность не найдена.");
        var status = await BuildStatusAsync(fresh, catalog, null, player, ct);
        return new Outcome(200, Status: status);
    }

    private static Outcome MapSourceError(string? reason) => reason switch
    {
        "no_access" => new Outcome(403, "Нет доступа к источнику сырья.", "forbidden"),
        "no_source" => new Outcome(404, "Источник сырья не найден."),
        "source_out_of_range" => new Outcome(
            409, "Источник сырья вне радиуса 5000.", "source_out_of_range"),
        "no_input" => new Outcome(409, "В источнике нет свободного шлака.", "no_input"),
        _ => new Outcome(409, "Источник сырья недоступен.", "source_out_of_range"),
    };
}
