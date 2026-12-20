using Izotope.Core.Mechanics.Ai;

namespace Izotope.Server.Features.Mechanics.Ai;

/// <summary>Тело PUT /api/mechanics/ai/program.</summary>
public sealed class AiProgramRequest
{
    public string? EntityId { get; init; }
    public AiProgram? Program { get; init; }
    public bool? Enabled { get; init; }
}
