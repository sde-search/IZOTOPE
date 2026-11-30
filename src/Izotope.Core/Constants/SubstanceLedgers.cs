namespace Izotope.Core.Constants;

/// <summary>
/// Константы LedgerId для всех веществ в TigerBeetle.
/// Каждое вещество имеет независимый баланс.
/// </summary>
public static class SubstanceLedgers
{
    /// <summary>Базовая структурная материя (LedgerId = 1).</summary>
    public static readonly LedgerId PrimordialMatter = new(1);

    /// <summary>Компонент топлива А — Протий, межзвёздный водород-1 (LedgerId = 2).</summary>
    public static readonly LedgerId Protium = new(2);
}