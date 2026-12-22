using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Storage;
using Izotope.Infrastructure.Postgres;
using Izotope.Server.Models;
using Izotope.Server.Realtime;

namespace Izotope.Server.Services;

public sealed partial class DisintegrationService
{
    private static readonly IReadOnlyDictionary<string, GameProperty> EmptyCatalog =
        new Dictionary<string, GameProperty>(StringComparer.Ordinal);

    private IReadOnlyDictionary<string, GameProperty> Catalog() =>
        _properties?.Catalog() ?? EmptyCatalog;

    private async Task<IReadOnlyDictionary<LedgerId, UInt128>> BalancesAsync(
        long entityId, CancellationToken ct)
    {
        if (_worldView != null)
            return await _worldView.GetBalancesAsync(entityId, ct);
        var result = new Dictionary<LedgerId, UInt128>();
        if (_ledger == null)
            return result;
        var entity = new EntityId((ulong)entityId);
        var accounts = SubstanceLedgers.AllSubstances
            .Select(id => AccountId.From(entity, id))
            .ToList();
        var posted = await _ledger.GetBalancesAsync(accounts);
        foreach (var id in SubstanceLedgers.AllSubstances)
        {
            if (posted.TryGetValue(AccountId.From(entity, id), out var mass)
                && mass.Value > UInt128.Zero)
                result[id] = mass.Value;
        }
        return result;
    }

    private async Task<DeviceResolution> ResolveDeviceAsync(
        WorldEntityRecord requested,
        IReadOnlyDictionary<string, GameProperty> catalog,
        CancellationToken ct)
    {
        var own = DisintegrationRules.PropertyWithReader(
            DisintegrationRules.Attached(requested, catalog), DisintegrationRules.Key);
        if (own != null)
        {
            if (string.Equals(requested.TemplateName, EntityTemplates.ShipModule, StringComparison.Ordinal)
                && requested.ParentEntityId != null)
                return new DeviceResolution(requested, DeviceMode.Mounted, own);
            if (DisintegrationRules.IsShip(requested.TemplateName))
                return new DeviceResolution(requested, DeviceMode.Own, own);
            return new DeviceResolution(requested, DeviceMode.Stationary, own);
        }

        if (_world != null)
        {
            var mounted = await _world.GetMountedModulesAsync(requested.Id, ct);
            foreach (var module in mounted)
            {
                var property = DisintegrationRules.PropertyWithReader(
                    DisintegrationRules.Attached(module, catalog), DisintegrationRules.Key);
                if (property != null)
                    return new DeviceResolution(module, DeviceMode.Mounted, property);
            }
        }
        return new DeviceResolution(null, DeviceMode.None, null);
    }

    private async Task<(WorldEntityRecord? Source, string? Reason)> FindSourceAsync(
        WorldEntityRecord requested,
        WorldEntityRecord? device,
        DeviceMode mode,
        DisintegrationSettings settings,
        IReadOnlyDictionary<string, GameProperty> catalog,
        AuthenticatedPlayer? player,
        long? preferredSourceId,
        CancellationToken ct)
    {
        if (mode == DeviceMode.None)
            return (requested, null);
        if (device == null)
            return (null, "no_property");
        if (mode == DeviceMode.Own)
            return (device, null);
        if (mode == DeviceMode.Mounted)
        {
            if (device.ParentEntityId is not long parentId || _world == null)
                return (null, "no_source");
            var parent = await _world.GetEntityWithSlotsAsync(parentId, ct);
            if (parent == null)
                return (null, "no_source");
            if (player != null && !OwnedEntityRules.HasAccess(parent, parentId, player))
                return (parent, "no_source");
            return (parent, null);
        }

        if (preferredSourceId is long explicitId)
        {
            if (_world == null)
                return (null, "no_source");
            var source = await _world.GetEntityWithSlotsAsync(explicitId, ct);
            if (source == null)
                return (null, "no_source");
            if (player != null && !OwnedEntityRules.HasAccess(source, explicitId, player))
                return (source, "no_access");
            if (!DisintegrationRules.SameOwner(device, source)
                || !DisintegrationRules.WithinSourceRadius(device, source))
                return (source, "source_out_of_range");
            var inputLedger = new LedgerId(settings.InputSubstance);
            var balances = await BalancesAsync(source.Id, ct);
            var input = DisintegrationRules.FreeInput(source, inputLedger, balances, catalog);
            return input.Available == UInt128.Zero ? (source, "no_input") : (source, null);
        }

        return await FindNearestStationarySourceAsync(
            device, settings, catalog, player, ct);
    }

    private async Task<(WorldEntityRecord? Source, string? Reason)> FindNearestStationarySourceAsync(
        WorldEntityRecord device,
        DisintegrationSettings settings,
        IReadOnlyDictionary<string, GameProperty> catalog,
        AuthenticatedPlayer? player,
        CancellationToken ct)
    {
        if (_world == null)
            return (null, "source_out_of_range");
        var nearby = await _world.FindNearbyAsync(
            device.X, device.Y, DisintegrationRules.SourceRadius, 64, ct);
        var candidates = nearby
            .Where(candidate => DisintegrationRules.SameOwner(device, candidate))
            .Where(candidate => player == null
                || OwnedEntityRules.HasAccess(candidate, candidate.Id, player))
            .Where(candidate => DisintegrationRules.WithinSourceRadius(device, candidate))
            .OrderBy(candidate => DisintegrationRules.DistanceSquared(device, candidate))
            .ThenBy(candidate => candidate.Id)
            .ToList();
        var inputLedger = new LedgerId(settings.InputSubstance);
        WorldEntityRecord? nearestAny = null;
        foreach (var candidate in candidates)
        {
            nearestAny ??= candidate;
            var balance = await InputBalanceAsync(candidate.Id, inputLedger, ct);
            var balances = new Dictionary<LedgerId, UInt128> { [inputLedger] = balance };
            if (DisintegrationRules.FreeInput(candidate, inputLedger, balances, catalog).Available > UInt128.Zero)
                return (candidate, null);
        }
        return nearestAny == null ? (null, "source_out_of_range") : (nearestAny, "no_input");
    }

    private async Task<UInt128> InputBalanceAsync(long entityId, LedgerId ledger, CancellationToken ct)
    {
        if (_ledger == null)
            return (await BalancesAsync(entityId, ct)).GetValueOrDefault(ledger);
        var account = AccountId.From(new EntityId((ulong)entityId), ledger);
        return (await _ledger.GetBalanceAsync(account)).Value;
    }

    private static string NameOf(WorldEntityRecord entity) =>
        string.IsNullOrWhiteSpace(entity.DisplayName)
            ? entity.BlueprintId ?? entity.TemplateName
            : entity.DisplayName.Trim();

    private static string ModeText(DeviceMode mode) => mode switch
    {
        DeviceMode.Own => "own",
        DeviceMode.Mounted => "mounted",
        DeviceMode.Stationary => "stationary",
        _ => "none",
    };

    private void EnqueueUpdated(long entityId, long turn, string status)
    {
        if (_realtime == null)
            return;
        _realtime.Enqueue(
            RealtimeStreams.Entity(entityId),
            turn,
            RealtimeEventTypes.MechanicUpdated,
            new MechanicUpdatedPayload
            {
                EntityId = entityId.ToString(CultureInfo.InvariantCulture),
                MechanicKey = DisintegrationRules.Key,
                Turn = turn,
                Status = status,
            });
    }
}
