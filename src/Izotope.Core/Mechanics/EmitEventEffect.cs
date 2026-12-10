using Izotope.Core.Constants;

namespace Izotope.Core.Mechanics;

/// <summary>Записать событие в журнал мира.</summary>
public sealed record EmitEventEffect(string Kind, string Message, EntityId? Entity) : MechanicEffect;
