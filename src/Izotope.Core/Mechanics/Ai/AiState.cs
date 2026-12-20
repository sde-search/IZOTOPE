namespace Izotope.Core.Mechanics.Ai;

/// <summary>Состояние механики ai в world_entities.state["ai"].</summary>
public sealed class AiState
{
    public AiProgram? Program { get; set; }
    public bool Enabled { get; set; }
    public int StepIndex { get; set; }
    public int WaitTurns { get; set; }
    public long WaitRemainingSeconds { get; set; }
    public long StuckSeconds { get; set; }
    public string Status { get; set; } = "idle";
    public string Message { get; set; } = "";
    public long LastTickTurn { get; set; }
    public string LastPositionGlyph { get; set; } = "";
    public int StuckTicks { get; set; }
}
