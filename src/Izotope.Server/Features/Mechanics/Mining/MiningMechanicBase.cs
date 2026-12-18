using System.Globalization;
using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;

namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Общая база механик добычи `mining.t1/t2/t3`: превью и часовой тик в трюм.</summary>
public abstract class MiningMechanicBase : IAsyncTurnMechanic
{
    private const int NearbyLimit = 64;

    public const string Unit = "квант/ч";

    public abstract int Tier { get; }
    public abstract string Key { get; }
    public abstract string Title { get; }
    public abstract string Description { get; }

    public IReadOnlyList<MechanicParameter> Parameters => MiningSettings.SchemaFor(Tier);

    public MechanicResult Evaluate(MechanicContext context)
    {
        var settings = MiningSettings.From(Tier, context.Parameters, context.Randomizer, context.Seed);
        return MechanicResult.Number(MiningMath.RatePerHour(settings, context.Channel), Unit);
    }

    public IReadOnlyList<string> ValidateParameters(IReadOnlyDictionary<string, string> parameters) =>
        MiningSettings.Validate(Tier, parameters);

    public IReadOnlyList<MechanicEffect> OnTick(MechanicRuntimeContext context) => [];

    public async Task<IReadOnlyList<MechanicEffect>> OnTickAsync(
        MechanicRuntimeContext runtime,
        CancellationToken ct = default)
    {
        if (LastTickTurnOf(runtime.StateJson) >= runtime.Turn)
            return [];

        if (!runtime.AllProperties.Any(property => string.Equals(
                PropertyRules.NormalizeKey(property.Reader),
                CargoCapacity.Key,
                StringComparison.Ordinal)))
            return [];

        var settings = MiningSettings.From(
            Tier, runtime.Context.Parameters, runtime.Randomizer, runtime.Seed);
        var amountPerHour = MiningMath.TransferAmount(settings, runtime.Context.Channel);
        if (amountPerHour == UInt128.Zero)
            return [];

        var activeProperty = runtime.AllProperties.FirstOrDefault(property => string.Equals(
            PropertyRules.NormalizeKey(property.Reader),
            Key,
            StringComparison.Ordinal));
        if (activeProperty == null)
            return [];

        var shipId = checked((long)runtime.EntityId.Value);
        var ship = await runtime.World.GetEntityAsync(shipId, ct);
        if (ship == null)
            return [];

        var share = MiningMath.PowerSharePermille(settings, runtime.AllCells, activeProperty);
        var radiusUnits = MiningMath.StarRadiusUnits(settings, share);
        var queryRadius = settings.Target == "planet" ? 0L : radiusUnits;
        var candidates = await runtime.World.FindNearbyAsync(
            ship.X, ship.Y, queryRadius, NearbyLimit, ct);

        var shipBalances = await runtime.World.GetBalancesAsync(shipId, ct);
        var installed = new Dictionary<LedgerId, UInt128>();
        foreach (var cell in runtime.AllCells)
            installed[cell.LedgerId] = installed.GetValueOrDefault(cell.LedgerId) + cell.Mass;

        var capacity = CargoCapacity.Resolve(
            runtime.AllProperties, runtime.Context.TotalMass, runtime.Randomizer, runtime.Seed).Capacity;
        var tank = TankCapacity.Resolve(
            runtime.AllProperties, runtime.Context.TotalMass, runtime.Randomizer, runtime.Seed).Capacity;
        var freeProtium = CargoLedger.Free(
            shipBalances.GetValueOrDefault(SubstanceLedgers.Protium),
            installed.GetValueOrDefault(SubstanceLedgers.Protium));
        var reserved = CargoLedger.ShipFuelReserve(freeProtium, tank);
        var used = CargoLedger.FreeCargoMass(shipBalances, installed, reserved);
        var free = capacity > used ? capacity - used : UInt128.Zero;
        if (free == UInt128.Zero)
            return [];

        foreach (var candidate in candidates)
        {
            if (candidate.Id == ship.Id)
                continue;
            if (candidate.ControllerPlayerId is { } targetController
                && targetController != ship.ControllerPlayerId)
                continue;
            if (ship.ControllerPlayerId == null
                && !MiningMath.IsStar(candidate.TemplateName)
                && !MiningMath.IsPlanet(candidate.TemplateName))
                continue;
            if (!MiningMath.TargetKindAllowed(settings.Target, candidate.TemplateName))
                continue;
            if (!MiningMath.InReach(
                    candidate.TemplateName,
                    ship.X,
                    ship.Y,
                    candidate.X,
                    candidate.Y,
                    radiusUnits))
                continue;

            var targetBalances = await runtime.World.GetBalancesAsync(candidate.Id, ct);
            var picked = MiningMath.PickSubstance(Tier, targetBalances, settings.SubstancePick);
            if (picked == null)
                continue;

            var available = targetBalances.GetValueOrDefault(picked.Value);
            var amount = amountPerHour;
            if (available < amount)
                amount = available;
            if (free < amount)
                amount = free;
            if (amount == UInt128.Zero)
                continue;

            return
            [
                new TransferEffect(
                    AccountId.From(new EntityId((ulong)candidate.Id), picked.Value),
                    AccountId.From(runtime.EntityId, picked.Value),
                    picked.Value,
                    amount),
                new SetStateEffect(
                    runtime.EntityId,
                    Key,
                    "{\"lastTickTurn\":" + runtime.Turn.ToString(CultureInfo.InvariantCulture) + "}"),
            ];
        }

        return [];
    }

    private static long LastTickTurnOf(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return -1;

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("lastTickTurn", out var value)
                && value.TryGetInt64(out var turn))
            {
                return turn;
            }
        }
        catch (JsonException)
        {
        }

        return -1;
    }
}
