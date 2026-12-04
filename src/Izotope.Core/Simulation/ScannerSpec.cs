namespace Izotope.Core.Simulation;

/// <summary>
/// Вещественный состав модуля сканера/передатчика (в целых квантах UInt128).
/// Чем больше ускоряющих компонентов (Xenium, чистые Signal и Anomaly),
/// тем выше скорость импульса (на сотые доли, без жёсткого потолка) и выше энергопотребление.
/// </summary>
public readonly record struct ScannerSpec(
    UInt128 CircuitMass,
    UInt128 QuantumLensMass,
    UInt128 SupercondMass,
    UInt128 XeniumMass,
    UInt128 SignalMass,
    UInt128 AnomalyMass)
{
    /// <summary>Базовый корабельный сканер (только Circuit, скорость 1.10× от корабля).</summary>
    public static readonly ScannerSpec Basic = new(
        CircuitMass: 100_000,
        QuantumLensMass: 0,
        SupercondMass: 0,
        XeniumMass: 0,
        SignalMass: 0,
        AnomalyMass: 0);
}
