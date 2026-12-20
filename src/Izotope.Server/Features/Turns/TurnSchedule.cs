namespace Izotope.Server.Features.Turns;

/// <summary>
/// Чистое правило выбора стартового next_tick_utc после рестарта:
/// сохранённое значение из БД принимается, только если оно не дальше одного интервала
/// в будущем. Устаревший «часовой» дедлайн в realtime-режиме сбрасывается на now+interval,
/// чтобы сервер не простаивал минуты до первого тика 1 Гц.
/// </summary>
public static class TurnSchedule
{
    public static (DateTimeOffset NextUtc, bool ResetStaleFuture) ResolveInitial(
        DateTimeOffset? saved,
        DateTimeOffset now,
        TimeSpan interval)
    {
        if (interval <= TimeSpan.Zero)
            interval = TimeSpan.FromSeconds(1);

        var fresh = now.Add(interval);
        if (!saved.HasValue)
            return (fresh, false);
        if (saved.Value > fresh)
            return (fresh, true);
        return (saved.Value, false);
    }
}
