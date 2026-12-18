namespace Izotope.Server.Features.Mechanics.Craft;

/// <summary>Производство T3 по чертежам из трюма по часовому тику.</summary>
public sealed class CraftT3Mechanic : CraftMechanicBase
{
    public override int Tier => 3;
    public override string Key => "craft.t3";
    public override string Title => "Производство T3";
    public override string Description => "Автоматическое производство по чертежам из трюма по часовому тику.";
}
