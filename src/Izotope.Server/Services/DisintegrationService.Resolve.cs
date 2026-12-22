using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Server.Features.Mechanics.Disintegration;
using Izotope.Server.Models;

namespace Izotope.Server.Services;

public sealed partial class DisintegrationService
{
    /// <summary>GET /api/mechanics/disintegration/status: только чтение, без сырых координат.</summary>
    public async Task<Outcome> GetStatusAsync(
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

        var status = await BuildStatusAsync(requested, Catalog(), null, player, ct);
        return new Outcome(200, Status: status);
    }

    private async Task<DisintegrationStatusDto> BuildStatusAsync(
        WorldEntityRecord requested,
        IReadOnlyDictionary<string, GameProperty> catalog,
        long? preferredSourceId,
        AuthenticatedPlayer? player,
        CancellationToken ct)
    {
        var deviceRes = await ResolveDeviceAsync(requested, catalog, ct);
        var device = deviceRes.Device;
        var mode = deviceRes.Mode;
        var property = deviceRes.Property;
        var hasMechanic = _mechanics == null || _mechanics.Find(DisintegrationRules.Key) != null;
        var settings = property != null
            ? DisintegrationSettings.From(property.Parameters)
            : DisintegrationSettings.From(null);
        var inputLedger = new LedgerId(settings.InputSubstance);
        var outputLedger = new LedgerId(settings.OutputSubstance);
        var reasons = new List<string>();

        if (device == null || property == null)
            reasons.Add("no_property");
        if (device != null && property != null && !hasMechanic)
            reasons.Add("no_mechanic");
        if (property != null && DisintegrationSettings.Validate(property.Parameters).Count > 0)
            reasons.Add("invalid_parameters");

        var state = device != null
            ? DisintegrationStateJson.Parse(MechanicContextBuilder.ReadState(device.State, DisintegrationRules.Key))
            : new DisintegrationState();
        var order = state.Order;

        WorldEntityRecord? source = null;
        string? sourceReason = null;
        if (device != null && mode != DeviceMode.None && order != null && order.SourceEntityId > 0)
        {
            source = _world != null ? await _world.GetEntityWithSlotsAsync(order.SourceEntityId, ct) : null;
            if (source == null)
                sourceReason = "source_out_of_range";
            else if (player != null && !OwnedEntityRules.HasAccess(source, source.Id, player))
                sourceReason = "no_access";
            else if (!DisintegrationRules.SameOwner(device, source))
                sourceReason = "source_out_of_range";
            else if (mode == DeviceMode.Stationary && !DisintegrationRules.WithinSourceRadius(device, source))
                sourceReason = "source_out_of_range";
            else if (mode == DeviceMode.Mounted && source.Id != device.ParentEntityId)
                sourceReason = "source_out_of_range";
            else if (mode == DeviceMode.Own && source.Id != device.Id)
                sourceReason = "source_out_of_range";
        }
        else
        {
            var found = await FindSourceAsync(
                requested, device, mode, settings, catalog, player, preferredSourceId, ct);
            source = found.Source;
            sourceReason = found.Reason;
        }
        if (sourceReason != null)
            reasons.Add(sourceReason);

        var inputView = new DisintegrationRules.InputView(UInt128.Zero, UInt128.Zero, UInt128.Zero);
        var outputBalance = UInt128.Zero;
        var outputCargo = UInt128.Zero;
        if (source != null)
        {
            var balances = await BalancesAsync(source.Id, ct);
            inputView = DisintegrationRules.FreeInput(source, inputLedger, balances, catalog);
            (outputBalance, outputCargo) = DisintegrationRules.OutputInfo(
                source, outputLedger, balances, catalog);
            if (mode != DeviceMode.None && !DisintegrationRules.HasReader(
                    DisintegrationRules.Attached(source, catalog), CargoCapacity.Key))
                reasons.Add("no_cargo");
        }
        if (device != null && order == null && inputView.Available == UInt128.Zero
            && !reasons.Contains("no_property"))
            reasons.Add("no_input");

        var usefulMass = UInt128.Zero;
        var efficiency = 0;
        if (device != null && property != null)
        {
            var built = MechanicContextBuilder.Build(
                device, property, catalog, Randomizer.Default, (ulong)device.Id);
            usefulMass = built.Channel.UsefulMass;
            efficiency = built.Channel.EfficiencyPermille;
        }
        var rate = DisintegrationMath.EffectiveRatePerHour(settings.RatePerHour, usefulMass);
        if (device != null && rate <= 0)
            reasons.Add("zero_rate");
        var effectivePause = order?.PauseReason;
        if (order != null)
        {
            effectivePause ??= sourceReason;
            if (effectivePause == null && inputView.Available == UInt128.Zero)
                effectivePause = "no_input";
        }
        if (effectivePause != null && !reasons.Contains(effectivePause))
            reasons.Add(effectivePause);

        var rateU = rate > 0 ? (UInt128)rate : UInt128.Zero;
        var previewBase = order != null ? DisintegrationStateJson.MassOf(order.Remaining) : inputView.Available;
        var (previewOut, previewLoss) = DisintegrationMath.Compute(previewBase, settings.YieldPermille);
        DisintegrationStatusDto.OrderDto? orderDto = null;
        if (order != null)
        {
            var initial = DisintegrationStateJson.MassOf(order.Initial);
            var remaining = DisintegrationStateJson.MassOf(order.Remaining);
            var processed = initial > remaining ? initial - remaining : UInt128.Zero;
            orderDto = new DisintegrationStatusDto.OrderDto
            {
                SourceEntityId = order.SourceEntityId.ToString(CultureInfo.InvariantCulture),
                Initial = initial.ToString(CultureInfo.InvariantCulture),
                Remaining = remaining.ToString(CultureInfo.InvariantCulture),
                Processed = processed.ToString(CultureInfo.InvariantCulture),
                StartedTurn = order.StartedTurn,
                LastTickTurn = order.LastTickTurn,
                Paused = effectivePause != null,
                PauseReason = effectivePause,
                RemainingSeconds = DisintegrationMath.RemainingSeconds(remaining, rateU)
                    .ToString(CultureInfo.InvariantCulture),
            };
        }

        var canStart = device != null
            && property != null
            && hasMechanic
            && order == null
            && source != null
            && sourceReason == null
            && inputView.Available > UInt128.Zero
            && rate > 0
            && !reasons.Contains("invalid_parameters")
            && !reasons.Contains("no_cargo");

        return new DisintegrationStatusDto
        {
            EntityId = requested.Id.ToString(CultureInfo.InvariantCulture),
            HasDevice = device != null,
            Mode = ModeText(mode),
            Device = device != null && property != null
                ? new DisintegrationStatusDto.DeviceDto
                {
                    EntityId = device.Id.ToString(CultureInfo.InvariantCulture),
                    Name = NameOf(device),
                    TemplateName = device.TemplateName,
                    BlueprintId = device.BlueprintId,
                    PropertyId = property.Id,
                    HasMechanic = hasMechanic,
                    UsefulMass = usefulMass.ToString(CultureInfo.InvariantCulture),
                    EfficiencyPermille = efficiency,
                    RatePerHour = rate.ToString(CultureInfo.InvariantCulture),
                }
                : null,
            Source = source != null
                ? new DisintegrationStatusDto.SourceDto
                {
                    EntityId = source.Id.ToString(CultureInfo.InvariantCulture),
                    Name = NameOf(source),
                    TemplateName = source.TemplateName,
                    Distance = device != null && mode == DeviceMode.Stationary
                        ? DisintegrationRules.DistanceText(device, source)
                        : "0",
                    InRange = sourceReason is not ("source_out_of_range" or "no_source" or "no_access"),
                }
                : null,
            Settings = new DisintegrationStatusDto.SettingsDto
            {
                Rate = settings.RatePerHour,
                YieldPermille = settings.YieldPermille,
                InputSubstance = settings.InputSubstance,
                OutputSubstance = settings.OutputSubstance,
                InputName = SubstanceNames.GetName(inputLedger),
                OutputName = SubstanceNames.GetName(outputLedger),
            },
            Input = new DisintegrationStatusDto.InputDto
            {
                LedgerId = settings.InputSubstance,
                Name = SubstanceNames.GetName(inputLedger),
                Available = inputView.Available.ToString(CultureInfo.InvariantCulture),
                Balance = inputView.Balance.ToString(CultureInfo.InvariantCulture),
                Installed = inputView.Installed.ToString(CultureInfo.InvariantCulture),
            },
            Output = new DisintegrationStatusDto.OutputDto
            {
                LedgerId = settings.OutputSubstance,
                Name = SubstanceNames.GetName(outputLedger),
                Balance = outputBalance.ToString(CultureInfo.InvariantCulture),
                CargoAvailable = outputCargo.ToString(CultureInfo.InvariantCulture),
            },
            RatePerHour = rate.ToString(CultureInfo.InvariantCulture),
            Order = orderDto,
            Paused = order != null && effectivePause != null,
            PauseReason = order != null ? effectivePause : null,
            CanStart = canStart,
            BlockedReasons = reasons,
            Preview = new DisintegrationStatusDto.PreviewDto
            {
                Amount = previewBase.ToString(CultureInfo.InvariantCulture),
                Output = previewOut.ToString(CultureInfo.InvariantCulture),
                Loss = previewLoss.ToString(CultureInfo.InvariantCulture),
                Seconds = DisintegrationMath.RemainingSeconds(previewBase, rateU)
                    .ToString(CultureInfo.InvariantCulture),
            },
        };
    }
}
