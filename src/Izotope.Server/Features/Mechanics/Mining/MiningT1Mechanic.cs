namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Добыча вещества яруса 1 в трюм по часовому тику.</summary>
public sealed class MiningT1Mechanic : MiningMechanicBase
{
    public override int Tier => 1;
    public override string Key => "mining.t1";
    public override string Title => "Добыча T1";
    public override string Description => "Автоматическая добыча вещества яруса 1 из цели в трюм по часовому тику.";
}
