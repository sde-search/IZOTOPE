using Izotope.Core.Simulation;

namespace Izotope.Server.Services;

/// <summary>Настройки топлива корабля, модификаторы и массы для закона расхода.</summary>
public sealed record ShipFuelProfileData(
    FuelSettings Settings,
    IReadOnlyList<IFuelConsumptionModifier> Modifiers,
    UInt128 Mass,
    UInt128 TotalMass,
    UInt128 CargoMass,
    string StateJson = "{}");
