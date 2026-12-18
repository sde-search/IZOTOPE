namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Добыча вещества яруса 2 в трюм по часовому тику.</summary>
public sealed class MiningT2Mechanic : MiningMechanicBase
{
    public override int Tier => 2;
    public override string Key => "mining.t2";
    public override string Title => "Добыча T2";
    public override string Description => "Автоматическая добыча вещества яруса 2 из цели в трюм по часовому тику.";
}
