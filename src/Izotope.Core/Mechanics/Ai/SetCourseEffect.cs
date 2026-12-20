using Izotope.Core.Constants;

namespace Izotope.Core.Mechanics.Ai;

/// <summary>Задать кораблю курс к точке (target). Обработчик — в Infrastructure/Mechanics.</summary>
public sealed record SetCourseEffect(EntityId Entity, long TargetX, long TargetY, long Speed = 42) : MechanicEffect;
