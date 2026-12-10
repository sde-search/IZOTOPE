using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Core.Mechanics;

/// <summary>Целочисленный закон скорости: полезная масса, масса, груз и параметры свойства.</summary>
public static class SpeedMath
{
    public static long Compute(
        SpeedSettings settings,
        UInt128 usefulMass,
        UInt128 mass,
        UInt128 totalMass,
        UInt128 cargoMass)
    {
        if (mass == UInt128.Zero || usefulMass == UInt128.Zero || settings.UsefulFactor <= 0)
            return 0;

        var useful = usefulMass * (UInt128)settings.UsefulFactor / 1000;
        if (useful == UInt128.Zero)
            return 0;

        Int128 raw = settings.Curve switch
        {
            "amount" => settings.ReferenceMass <= 0
                ? 0
                : (Int128)settings.Base * (Int128)useful / settings.ReferenceMass,
            "sqrt" => settings.ReferenceMass <= 0
                ? 0
                : (Int128)settings.Base
                    * (Int128)IntegerMath.Sqrt(useful * (UInt128)settings.ReferenceMass)
                    / (Int128)mass,
            _ => (Int128)settings.Base * (Int128)useful / (Int128)mass,
        };

        var penalty = totalMass == UInt128.Zero
            ? 0
            : (long)(cargoMass * (UInt128)settings.CargoPenalty / totalMass);
        if (penalty > 1000)
            penalty = 1000;
        raw = raw * (1000 - penalty) / 1000;

        var max = Math.Max(settings.Max, settings.Min);
        if (raw < settings.Min)
            raw = settings.Min;
        if (raw > max)
            raw = max;
        return (long)raw;
    }
}
