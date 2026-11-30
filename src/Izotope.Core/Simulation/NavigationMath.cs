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
}