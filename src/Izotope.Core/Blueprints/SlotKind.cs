namespace Izotope.Core.Blueprints;

/// <summary>
/// Тип слота в чертеже:
/// - Material: листовой слот, принимающий конкретное вещество (LedgerId + масса);
/// - Module: контейнерный слот, принимающий вложенный чертёж (модуль/узел).
/// </summary>
public enum SlotKind
{
    Material = 0,
    Module = 1,
}
