namespace Izotope.Core.Blueprints;

/// <summary>Ось вещества, которую свойство умеет взвешивать. Invert: рост оси уменьшает свойство.</summary>
public readonly record struct PropertyAxisRule(string Axis, bool Invert);
