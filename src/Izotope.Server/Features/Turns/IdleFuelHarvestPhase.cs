namespace Izotope.Server.Features.Turns;

/// <summary>
/// Фаза 200: пассивный сбор звёздного ветра (CoronaPlasma → Protium) для кораблей на стоянке.
/// </summary>
public sealed class IdleFuelHarvestPhase : IServerTurnPhase
{
    public int Order => 200;

    private readonly FuelTurnHandler? _fuelHandler;

    public IdleFuelHarvestPhase(FuelTurnHandler? fuelHandler = null)
    {
        _fuelHandler = fuelHandler;
    }

    public async Task ExecuteAsync(TurnTickContext context, CancellationToken ct = default)
    {
        if (_fuelHandler != null)
            await _fuelHandler.ProcessIdleHarvestAsync(context.MovedShipIds, context.CurrentTurn, ct);
    }
}
