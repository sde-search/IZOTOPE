namespace Izotope.Core.Simulation;

/// <summary>Модификатор расхода топлива на фиксированное число промилле.</summary>
public sealed class PermilleFuelModifier : IFuelConsumptionModifier
{
    private readonly long _deltaPermille;

    public PermilleFuelModifier(long deltaPermille)
    {
        _deltaPermille = deltaPermille;
    }

    public long GetDeltaPermille(string antennaMode) => _deltaPermille;
}
