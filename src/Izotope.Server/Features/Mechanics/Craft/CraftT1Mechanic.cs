namespace Izotope.Server.Features.Mechanics.Craft;

/// <summary>Производство T1 по чертежам из трюма по часовому тику.</summary>
public sealed class CraftT1Mechanic : CraftMechanicBase
{
    public override int Tier => 1;
    public override string Key => "craft.t1";
    public override string Title => "Производство T1";
    public override string Description => "Автоматическое производство по чертежам из трюма по часовому тику.";
}
