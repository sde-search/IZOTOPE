using Izotope.Core.Blueprints;

namespace Izotope.Core.Mechanics;

/// <summary>Механика канала: ключ свойства, параметры и чистая оценка для превью.</summary>
public interface IMechanic
{
    string Key { get; }
    string Title { get; }
    string Description { get; }
    IReadOnlyList<MechanicParameter> Parameters { get; }
    MechanicResult Evaluate(MechanicContext context);
    IReadOnlyList<string> ValidateParameters(IReadOnlyDictionary<string, string> parameters) => [];
}
