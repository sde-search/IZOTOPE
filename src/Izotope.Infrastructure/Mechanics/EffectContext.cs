using Izotope.Core.Constants;
using Izotope.Infrastructure.Postgres;
using Izotope.Infrastructure.TigerBeetle;

namespace Izotope.Infrastructure.Mechanics;

/// <summary>Зависимости shell-исполнителя эффектов.</summary>
public sealed class EffectContext
{
    public long Turn { get; init; }
    public WorldRepository? World { get; init; }
    public WorldEventRepository? Events { get; init; }
    public PlayerRepository? Players { get; init; }
    public TigerBeetleLedgerService? Ledger { get; init; }

    /// <summary>Ключи, созданные CreatePlayerEffect, для вывода игроку.</summary>
    public List<(long PlayerId, string ApiKey)> CreatedPlayerKeys { get; init; } = [];
}
