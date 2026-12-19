namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Ответ статуса добычи: все каналы `mining.tN` на сущности.</summary>
public sealed class MiningStatusResponse
{
    public string EntityId { get; init; } = "";
    public IReadOnlyList<MiningChannelStatus> Channels { get; init; } = [];
}
