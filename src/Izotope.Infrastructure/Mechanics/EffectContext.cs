using Izotope.Core.Storage;
using Izotope.Core.Constants;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Infrastructure.Mechanics;

/// <summary>Зависимости shell-исполнителя эффектов.</summary>
public sealed class EffectContext
{
    public long Turn { get; init; }
    public WorldRepository? World { get; init; }
    public WorldEventRepository? Events { get; init; }
    public PlayerRepository? Players { get; init; }
    public ILedgerService? Ledger { get; init; }
    public Izotope.Infrastructure.Postgres.INavigationRepository? Navigation { get; init; }

    /// <summary>Ключи, созданные CreatePlayerEffect, для вывода игроку.</summary>
    public List<(long PlayerId, string ApiKey)> CreatedPlayerKeys { get; init; } = [];

    /// <summary>Сущности, созданные BuildEntityEffect (эффект → id), для отката.</summary>
    public Dictionary<Izotope.Core.Mechanics.MechanicEffect, long> CreatedEntities { get; } =
        new(ReferenceEqualityComparer.Instance);

    /// <summary>Прежние состояния механик до SetStateEffect, для отката.</summary>
    public Dictionary<(long EntityId, string Key), string> PreviousMechanicState { get; } = [];

    /// <summary>Id событий, записанных EmitEventEffect, для отката.</summary>
    public Dictionary<Izotope.Core.Mechanics.MechanicEffect, long> EmittedEventIds { get; } =
        new(ReferenceEqualityComparer.Instance);

    /// <summary>Ключи отката ConvertSubstanceEffect, уникальные на эффект.</summary>
    public Dictionary<Izotope.Core.Mechanics.MechanicEffect, string> ConvertRollbackKeys { get; } =
        new(ReferenceEqualityComparer.Instance);

    /// <summary>Id прямых переводов TransferEffect/TransferBatchEffect/BuildEntityEffect, для стабильного отката.</summary>
    public Dictionary<Izotope.Core.Mechanics.MechanicEffect, List<UInt128>> AppliedTransferIds { get; } =
        new(ReferenceEqualityComparer.Instance);

    /// <summary>Id кораблей, которым SetCourseEffectHandler создал курс, для отката.</summary>
    public HashSet<long> AppliedCourses { get; } = [];
}
