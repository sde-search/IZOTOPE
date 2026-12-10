using Izotope.Core.Constants;

namespace Izotope.Core.Mechanics;

/// <summary>Записать JSON состояния механики на сущность.</summary>
public sealed record SetStateEffect(EntityId Entity, string MechanicKey, string Json) : MechanicEffect;
