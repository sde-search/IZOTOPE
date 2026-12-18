namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Добыча вещества яруса 3 в трюм по часовому тику.</summary>
public sealed class MiningT3Mechanic : MiningMechanicBase
{
    public override int Tier => 3;
    public override string Key => "mining.t3";
    public override string Title => "Добыча T3";
    public override string Description => "Автоматическая добыча вещества яруса 3 из цели в трюм по часовому тику.";
}
