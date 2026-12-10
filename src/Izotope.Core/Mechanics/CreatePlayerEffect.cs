using Izotope.Core.Constants;

namespace Izotope.Core.Mechanics;

/// <summary>Создать игрока с указанным кораблём.</summary>
public sealed record CreatePlayerEffect(EntityId Ship, string DisplayName) : MechanicEffect;
