using Izotope.Core.Constants;

namespace Izotope.Core.Mechanics;

/// <summary>Удалить сущность.</summary>
public sealed record DeleteEntityEffect(EntityId Entity) : MechanicEffect;
