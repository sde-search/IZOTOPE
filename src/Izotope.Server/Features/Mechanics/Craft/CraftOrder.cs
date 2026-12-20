namespace Izotope.Server.Features.Mechanics.Craft;

/// <summary>Единственный заказ станка: снимок чертежа, компоненты и прогресс.</summary>
public sealed class CraftOrder
{
    public string BlueprintId { get; set; } = "";
    public string BlueprintName { get; set; } = "";
    public string Category { get; set; } = "";
    public List<CraftOrderCell> Cells { get; set; } = [];
    public List<string> Properties { get; set; } = [];
    public Dictionary<string, string> Components { get; set; } = new(StringComparer.Ordinal);
    public string TotalMass { get; set; } = "0";
    public string Progress { get; set; } = "0";
    public long LastTickTurn { get; set; } = -1;
    public long ProgressRemainder { get; set; }
    public long FuelRemainder { get; set; }
    public long ElapsedSeconds { get; set; }
}
