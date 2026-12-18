namespace Izotope.Server.Features.Mechanics.Craft;

/// <summary>Ячейка чертежа, зафиксированная в заказе производства (масса строкой UInt128).</summary>
public sealed class CraftOrderCell
{
    public int Id { get; set; }
    public uint LedgerId { get; set; }
    public string Mass { get; set; } = "0";
}
