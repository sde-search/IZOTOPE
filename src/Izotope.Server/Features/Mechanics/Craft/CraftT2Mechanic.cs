namespace Izotope.Server.Features.Mechanics.Craft;

/// <summary>Производство T2 по чертежам из трюма по часовому тику.</summary>
public sealed class CraftT2Mechanic : CraftMechanicBase
{
    public override int Tier => 2;
    public override string Key => "craft.t2";
    public override string Title => "Производство T2";
    public override string Description => "Автоматическое производство по чертежам из трюма по часовому тику.";
}
