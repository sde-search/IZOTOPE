namespace Izotope.Core.Blueprints;

/// <summary>Вес оси на конкретном чертеже. Сумма весов свойства равна 1000.</summary>
public readonly record struct PropertyWeight(string Axis, int Weight);
