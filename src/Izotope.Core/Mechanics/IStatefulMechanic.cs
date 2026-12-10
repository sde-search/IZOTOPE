using Izotope.Core.Blueprints;

namespace Izotope.Core.Mechanics;

/// <summary>Механика с версией и миграцией собственного состояния.</summary>
public interface IStatefulMechanic : IMechanic
{
    int StateVersion { get; }
    string CreateInitialState(MechanicContext context);
    string Migrate(string oldJson, int oldVersion);
}
