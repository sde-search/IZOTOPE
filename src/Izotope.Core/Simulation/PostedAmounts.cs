namespace Izotope.Core.Simulation;

/// <summary>
/// Проводки одного счёта TigerBeetle. Баланс имеет смысл только пока дебет не больше кредита:
/// беззнаковая разность при перерасходе оборачивается и маскирует потерю вещества.
/// </summary>
public readonly record struct PostedAmounts(UInt128 CreditsPosted, UInt128 DebitsPosted)
{
    public bool NonNegative => DebitsPosted <= CreditsPosted;

    public UInt128 Balance => NonNegative ? CreditsPosted - DebitsPosted : UInt128.Zero;
}
