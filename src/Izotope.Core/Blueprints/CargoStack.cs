using Izotope.Core.Constants;

namespace Izotope.Core.Blueprints;

/// <summary>Одна стопка трюма: вещество и кванты сверх массы, уже лежащей в слотах.</summary>
public readonly record struct CargoStack(LedgerId Ledger, UInt128 Amount);
