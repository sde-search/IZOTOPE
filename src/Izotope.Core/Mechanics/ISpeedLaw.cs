namespace Izotope.Core.Mechanics;

/// <summary>
/// Закон скорости: ShipStatsProvider берёт свойство, чей reader есть в MechanicRegistry как ISpeedLaw.
/// Новый ключ скорости не требует правки Features/Turns.
/// </summary>
public interface ISpeedLaw : IMechanic
{
}
