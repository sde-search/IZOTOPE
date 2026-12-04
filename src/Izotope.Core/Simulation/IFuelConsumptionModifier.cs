namespace Izotope.Core.Simulation;

/// <summary>
/// Расширяемый модификатор расхода топлива (для будущих механик:
/// масса трюма, тип двигателя, ежечасные карточки-баффы и т.д.).
/// Возвращает изменение расхода в промилле (1000 = 100%, например -50 = экономия 5%, +30 = +3%).
/// </summary>
public interface IFuelConsumptionModifier
{
    long GetDeltaPermille(string antennaMode);
}
