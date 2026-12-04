namespace Izotope.Core.Simulation;

/// <summary>
/// Чистая целочисленная физика сканирования, скорости импульсов,
/// фокусировки луча 360°, энергопотребления, +3% расхода при приёме и отражения (эха).
/// Никаких float/double/decimal.
/// </summary>
public static class ScannerPhysics
{
    /// <summary>Базовая скорость сигнала: 1100‰ = 1.10× скорости корабля.</summary>
    public const long BaseSpeedPermille = 1_100;

    /// <summary>Надбавка к расходу топлива в режиме «Приём»: +3% (3 / 100).</summary>
    public const ulong ReceiveOverheadPercent = 3;

    /// <summary>
    /// Вычисляет скорость импульса в промилле от базовой скорости корабля (1000 = 1.00×).
    /// Рост сублинейный (корень) на сотые доли, без жёсткого потолка:
    /// - Circuit: база 1100‰ (1.10×);
    /// - QuantumLens / Supercond / Xenium / чистые Signal + Anomaly: прибавляют сотые доли.
    /// </summary>
    public static long ComputeSignalSpeedPermille(ScannerSpec spec)
    {
        // Взвешенная «квантовая проводимость» состава сканера (в целых квантах)
        UInt128 effective =
            spec.QuantumLensMass
            + spec.SupercondMass * 2
            + spec.XeniumMass * 10
            + spec.SignalMass * 25
            + spec.AnomalyMass * 40;

        if (effective == UInt128.Zero)
            return BaseSpeedPermille;

        // Сублинейный рост: +10‰ (+0.01×) требует ~1 000 000 условных единиц,
        // +100‰ (+0.10×) требует в 100 раз больше (100 000 000), без искусственного потолка.
        var bonus = IntegerMath.Sqrt(effective / 10_000);
        var bonusLong = bonus > (UInt128)long.MaxValue / 2 ? long.MaxValue / 2 : (long)bonus;
        return BaseSpeedPermille + bonusLong;
    }

    /// <summary>
    /// Скорость распространения импульса сканера/сообщения в целых единицах координат за часовой тик.
    /// </summary>
    public static long ComputeSignalSpeed(long baseShipSpeed, ScannerSpec spec)
    {
        var safeShip = Math.Max(1L, baseShipSpeed);
        var permille = ComputeSignalSpeedPermille(spec);
        var speed = (safeShip * permille) / 1_000;
        return Math.Max(safeShip + 1, speed);
    }

    /// <summary>
    /// Дальность луча с учётом его ширины (1..360°) и оптики/мощности сканера.
    /// При 360° — круговая дальность; при сужении луча дальность растёт как sqrt(360 / width).
    /// </summary>
    public static long ComputeBeamRange(ScannerSpec spec, int sectorWidthDeg, long baseCircleRange)
    {
        var width = Math.Clamp(sectorWidthDeg, 1, 360);
        var safeBase = Math.Max(1L, baseCircleRange);

        // Бонус дальности от оптики (QuantumLens) и мощности (Supercond): тоже сублинейный
        var opticEffective = spec.QuantumLensMass + spec.SupercondMass;
        var opticBonusPermille = opticEffective > UInt128.Zero
            ? (long)UInt128.Min((UInt128)20_000, IntegerMath.Sqrt(opticEffective / 10_000))
            : 0L;

        var scaledCircle = (safeBase * (1_000 + opticBonusPermille)) / 1_000;

        // Фокусировка 100% бюджета мощности в сектор width°:
        // scale100 = sqrt(360 * 10000 / width) -> 100 при 360°, 200 при 90°, 346 при 30°, 1897 при 1°
        var ratioScaled = new UInt128(0, 360UL * 10_000UL) / (ulong)width;
        var focusFactor100 = (long)IntegerMath.Sqrt(ratioScaled);

        return Math.Max(1L, (scaledCircle * focusFactor100) / 100);
    }

    /// <summary>
    /// Энергопотребление одного импульса передачи.
    /// Растёт квадратично от бонуса скорости (сверхбыстрые импульсы требуют колоссальной энергии).
    /// </summary>
    public static UInt128 ComputePulseEnergyCost(ScannerSpec spec, UInt128 baseEnergyCost)
    {
        var bonus = (ulong)Math.Max(0L, ComputeSignalSpeedPermille(spec) - BaseSpeedPermille);
        if (bonus == 0)
            return baseEnergyCost;

        var bonusSq = new UInt128(0, bonus) * bonus;
        // Каждые +100‰ (+0.10×) добавляют +100% базовой энергии, +500‰ (+0.50×) -> +2500% (26× от базы)
        var extra = (baseEnergyCost * bonusSq) / 10_000;
        return baseEnergyCost + extra;
    }

    /// <summary>
    /// Расчёт +3% надбавки к расходу топлива в режиме «Приём».
    /// Остаток от целочисленного деления на 100 не отбрасывается (возвращается для учёта в энтропии).
    /// Инвариант: ExtraFuel * 100 + EntropyRemainder == baseFuelConsumption * 3.
    /// </summary>
    public static (UInt128 ExtraFuel, UInt128 EntropyRemainder) ComputeReceiveFuelOverhead(
        UInt128 baseFuelConsumption)
    {
        var scaled = baseFuelConsumption * ReceiveOverheadPercent;
        var extra = scaled / 100;
        var remainder = scaled % 100;
        return (extra, remainder);
    }

    /// <summary>
    /// Вычисляет номер хода, на котором отражённое от объекта эхо вернётся к отправителю.
    /// </summary>
    public static long ComputeEchoArrivalTurn(long hitTurn, long distanceToSender, long signalSpeed)
    {
        var safeSpeed = Math.Max(1L, signalSpeed);
        var safeDist = Math.Max(0L, distanceToSender);
        var returnHours = safeDist == 0 ? 0 : (safeDist + safeSpeed - 1) / safeSpeed;
        return hitTurn + returnHours;
    }
}
