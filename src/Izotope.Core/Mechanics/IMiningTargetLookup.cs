using Izotope.Core.Constants;
using Izotope.Core.Storage;

namespace Izotope.Core.Mechanics;

/// <summary>
/// Поиск цели добычи. Не часть <see cref="IWorldView"/>: общий мир не знает правил майнинга.
/// SQL-ускорение живёт в адаптере сервера.
/// </summary>
public interface IMiningTargetLookup
{
    // Issue: mining-port — цель добычи не метод мира
    Task<WorldEntityRecord?> FindNearestAllowedTargetAsync(
        long minerId,
        long x,
        long y,
        long radius,
        string targetFilter,
        long? minerControllerId,
        LedgerId? substance = null,
        CancellationToken ct = default);
}
