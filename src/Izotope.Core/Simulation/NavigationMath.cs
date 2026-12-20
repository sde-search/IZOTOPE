namespace Izotope.Core.Simulation;

/// <summary>
/// Детерминированная математика движения кораблей.
/// Все вычисления — строго в целых числах (long / UInt128), без float/double.
/// </summary>
public static class NavigationMath
{
    /// <summary>
    /// Вычисляет один шаг движения корабля от (currentX, currentY) к (targetX, targetY)
    /// со скоростью speed (единиц координат за шаг/тик).
    /// </summary>
    public static NavigationStepResult CalculateStep(
        long currentX, long currentY,
        long targetX, long targetY,
        long speed)
    {
        if (speed <= 0)
            speed = 1;

        var dx = targetX - currentX;
        var dy = targetY - currentY;

        // Квадрат дистанции
        var dxAbs = dx < 0 ? (ulong)(-dx) : (ulong)dx;
        var dyAbs = dy < 0 ? (ulong)(-dy) : (ulong)dy;

        var dxBig = new UInt128(0, dxAbs);
        var dyBig = new UInt128(0, dyAbs);

        var distSq = dxBig * dxBig + dyBig * dyBig;
        var distance = IntegerMath.Sqrt(distSq);

        // Уже на месте или дистанция = 0
        if (distance <= UInt128.Zero)
        {
            return new NavigationStepResult
            {
                NewX = targetX,
                NewY = targetY,
                Arrived = true,
                RemainingDistance = UInt128.Zero,
            };
        }

        var speedU128 = new UInt128(0, (ulong)(speed < 0 ? 0 : speed));

        // Если дистанция ≤ speed — прибываем точно
        if (distance <= speedU128)
        {
            return new NavigationStepResult
            {
                NewX = targetX,
                NewY = targetY,
                Arrived = true,
                RemainingDistance = UInt128.Zero,
            };
        }

        // Сдвиг: newX = currentX + dx * speed / distance
        // Используем UInt128 для промежуточных вычислений
        var stepX = dxBig * speedU128 / distance;
        var stepY = dyBig * speedU128 / distance;

        // При малой скорости целочисленное деление может дать 0/0.
        // Положительная скорость обязана сдвинуть корабль хотя бы на 1 по доминирующей оси.
        if (stepX == UInt128.Zero && stepY == UInt128.Zero)
        {
            if (dxAbs >= dyAbs)
                stepX = UInt128.One;
            else
                stepY = UInt128.One;
        }

        // Применяем знак
        long newX = currentX;
        long newY = currentY;

        if (dx >= 0)
            newX += (long)(stepX & UInt64.MaxValue);
        else
            newX -= (long)(stepX & UInt64.MaxValue);

        if (dy >= 0)
            newY += (long)(stepY & UInt64.MaxValue);
        else
            newY -= (long)(stepY & UInt64.MaxValue);

        // Новая дистанция до цели
        var remDx = targetX - newX;
        var remDy = targetY - newY;
        var remDxAbs = remDx < 0 ? (ulong)(-remDx) : (ulong)remDx;
        var remDyAbs = remDy < 0 ? (ulong)(-remDy) : (ulong)remDy;
        var remDistSq = new UInt128(0, remDxAbs) * new UInt128(0, remDxAbs)
                      + new UInt128(0, remDyAbs) * new UInt128(0, remDyAbs);
        var remaining = IntegerMath.Sqrt(remDistSq);

        return new NavigationStepResult
        {
            NewX = newX,
            NewY = newY,
            Arrived = false,
            RemainingDistance = remaining,
        };
    }

    /// <summary>
    /// Целочисленный шаг к точке за dtSeconds с сохранением остатка дистанции.
    /// При dtSeconds=3600 и remainder=0 совпадает с CalculateStep.
    /// </summary>
    public static NavigationStepResult CalculateStepWithDt(
        long currentX,
        long currentY,
        long targetX,
        long targetY,
        long speed,
        long dtSeconds,
        long distRemainder = 0,
        long remainingSeconds = -1,
        long remainderX = 0,
        long remainderY = 0)
    {
        if (speed <= 0)
            speed = 1;

        var dx = targetX - currentX;
        var dy = targetY - currentY;
        var dxAbs = dx < 0 ? (ulong)(-dx) : (ulong)dx;
        var dyAbs = dy < 0 ? (ulong)(-dy) : (ulong)dy;
        var dxBig = new UInt128(0, dxAbs);
        var dyBig = new UInt128(0, dyAbs);
        var distance = IntegerMath.Sqrt(dxBig * dxBig + dyBig * dyBig);
        var nextRemainingSeconds = remainingSeconds < 0
            ? -1
            : Math.Max(0, remainingSeconds - Math.Max(0, dtSeconds));

        if (distance <= UInt128.Zero)
        {
            return new NavigationStepResult
            {
                NewX = targetX,
                NewY = targetY,
                Arrived = true,
                RemainingDistance = UInt128.Zero,
                RemainingSeconds = Math.Max(0, nextRemainingSeconds),
                DistRemainder = 0,
            };
        }

        var step = IntegerRateAccumulator.Advance(
            new UInt128(0, (ulong)speed), dtSeconds, Math.Max(0, distRemainder));
        var move = step.WholeDelta;
        if (move >= distance)
        {
            return new NavigationStepResult
            {
                NewX = targetX,
                NewY = targetY,
                Arrived = true,
                RemainingDistance = UInt128.Zero,
                RemainingSeconds = Math.Max(0, nextRemainingSeconds),
                DistRemainder = step.NewRemainder,
            };
        }

        if (move == UInt128.Zero)
        {
            return new NavigationStepResult
            {
                NewX = currentX,
                NewY = currentY,
                Arrived = false,
                RemainingDistance = distance,
                RemainingSeconds = nextRemainingSeconds,
                DistRemainder = step.NewRemainder,
                RemainderX = Math.Max(0, remainderX),
                RemainderY = Math.Max(0, remainderY),
            };
        }

        var moveBits = move > (UInt128)ulong.MaxValue ? ulong.MaxValue : (ulong)move;
        var totalX = dxBig * moveBits + (UInt128)Math.Max(0, remainderX);
        var totalY = dyBig * moveBits + (UInt128)Math.Max(0, remainderY);
        var divisor = distance == UInt128.Zero ? UInt128.One : distance;
        var stepX = totalX / divisor;
        var stepY = totalY / divisor;
        var nextRemX = (long)Math.Min((ulong)long.MaxValue, (ulong)(totalX % divisor));
        var nextRemY = (long)Math.Min((ulong)long.MaxValue, (ulong)(totalY % divisor));
        if (stepX == UInt128.Zero && stepY == UInt128.Zero)
        {
            // Смещение ещё не накопило целую единицу по осям: возвращаем шаг в накопитель,
            // чтобы 3600 шагов по 1s дали ту же итоговую точку, что один шаг 3600s.
            return new NavigationStepResult
            {
                NewX = currentX,
                NewY = currentY,
                Arrived = false,
                RemainingDistance = distance,
                RemainingSeconds = nextRemainingSeconds,
                DistRemainder = step.NewRemainder + IntegerRateAccumulator.SecondsPerHour,
                RemainderX = Math.Max(0, remainderX),
                RemainderY = Math.Max(0, remainderY),
            };
        }

        var newX = currentX + (dx >= 0 ? (long)stepX : -(long)stepX);
        var newY = currentY + (dy >= 0 ? (long)stepY : -(long)stepY);
        // При dt=3600 сохраняем старую гарантию сдвига хотя бы на 1 по доминирующей оси.
        if (newX == currentX && newY == currentY && dtSeconds >= IntegerRateAccumulator.SecondsPerHour)
        {
            if (dxAbs >= dyAbs)
                newX += dx >= 0 ? 1 : -1;
            else
                newY += dy >= 0 ? 1 : -1;
            nextRemX = 0;
            nextRemY = 0;
        }
        else if (newX == currentX && newY == currentY)
        {
            return new NavigationStepResult
            {
                NewX = currentX,
                NewY = currentY,
                Arrived = false,
                RemainingDistance = distance,
                RemainingSeconds = nextRemainingSeconds,
                DistRemainder = step.NewRemainder + IntegerRateAccumulator.SecondsPerHour,
                RemainderX = Math.Max(0, remainderX),
                RemainderY = Math.Max(0, remainderY),
            };
        }
        var remDx = targetX - newX;
        var remDy = targetY - newY;
        var remDxAbs = remDx < 0 ? (ulong)(-remDx) : (ulong)remDx;
        var remDyAbs = remDy < 0 ? (ulong)(-remDy) : (ulong)remDy;
        var remaining = IntegerMath.Sqrt(
            new UInt128(0, remDxAbs) * new UInt128(0, remDxAbs)
            + new UInt128(0, remDyAbs) * new UInt128(0, remDyAbs));

        return new NavigationStepResult
        {
            NewX = newX,
            NewY = newY,
            Arrived = false,
            RemainingDistance = remaining,
            RemainingSeconds = nextRemainingSeconds,
            DistRemainder = step.NewRemainder,
            RemainderX = nextRemX,
            RemainderY = nextRemY,
        };
    }

    /// <summary>
    /// Целочисленный шаг по азимуту за dtSeconds. Остатки по X/Y сохраняются в масштабе 1/(3600*10000).
    /// При dtSeconds=3600 и остатках 0 совпадает с CalculateHeadingStep.
    /// </summary>
    public static NavigationStepResult CalculateHeadingStepWithDt(
        long currentX,
        long currentY,
        int headingDeg,
        long speed,
        long remainingSeconds,
        long dtSeconds,
        long remainderX = 0,
        long remainderY = 0)
    {
        if (speed <= 0)
            speed = 1;

        var (cos, sin) = DirectionTable.GetVector(headingDeg);
        const long denom = IntegerRateAccumulator.SecondsPerHour * DirectionTable.Scale;
        var dx = ScaledAxisStep(speed, cos, dtSeconds, remainderX, denom, out var nextRemX);
        var dy = ScaledAxisStep(speed, sin, dtSeconds, remainderY, denom, out var nextRemY);
        var nextRemaining = Math.Max(0, remainingSeconds - Math.Max(0, dtSeconds));
        var arrived = nextRemaining == 0;
        var remDist = arrived
            ? UInt128.Zero
            : new UInt128(0, (ulong)nextRemaining) * new UInt128(0, (ulong)speed)
                / (UInt128)IntegerRateAccumulator.SecondsPerHour;

        return new NavigationStepResult
        {
            NewX = currentX + dx,
            NewY = currentY + dy,
            Arrived = arrived,
            RemainingDistance = remDist,
            RemainingSeconds = nextRemaining,
            RemainderX = nextRemX,
            RemainderY = nextRemY,
        };
    }

    private static long ScaledAxisStep(
        long speed,
        long axisFactor,
        long dtSeconds,
        long remainder,
        long denom,
        out long nextRemainder)
    {
        var magnitude = axisFactor < 0 ? -axisFactor : axisFactor;
        var total = (Int128)speed * magnitude * Math.Max(0, dtSeconds) + Math.Max(0, remainder);
        var whole = (long)(total / denom);
        nextRemainder = (long)(total % denom);
        return axisFactor < 0 ? -whole : whole;
    }

    /// <summary>
    /// Вычисляет один целочисленный шаг движения по азимуту (0..359°) со скоростью speed.
    /// Завершается (Arrived = true), когда истекает remainingHours.
    /// </summary>
    public static NavigationStepResult CalculateHeadingStep(
        long currentX, long currentY,
        int headingDeg,
        long speed,
        long remainingHours)
    {
        if (speed <= 0)
            speed = 1;

        var (cos, sin) = DirectionTable.GetVector(headingDeg);
        var dx = (speed * cos) / DirectionTable.Scale;
        var dy = (speed * sin) / DirectionTable.Scale;

        // Гарантируем сдвиг хотя бы на 1 единицу по доминирующей оси при малой скорости
        if (dx == 0 && dy == 0)
        {
            if (Math.Abs(cos) >= Math.Abs(sin))
                dx = cos >= 0 ? 1 : -1;
            else
                dy = sin >= 0 ? 1 : -1;
        }

        var nextHours = remainingHours > 1 ? remainingHours - 1 : 0;
        var arrived = nextHours == 0;
        var remDist = arrived ? UInt128.Zero : new UInt128(0, (ulong)nextHours) * new UInt128(0, (ulong)speed);

        return new NavigationStepResult
        {
            NewX = currentX + dx,
            NewY = currentY + dy,
            Arrived = arrived,
            RemainingDistance = remDist,
        };
    }
}