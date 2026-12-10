using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Infrastructure.Mechanics;

/// <summary>Создаёт игрока и запоминает выданный ключ в shell.</summary>
public sealed class CreatePlayerEffectHandler : IEffectHandler
{
    public Type EffectType => typeof(CreatePlayerEffect);

    public async Task ApplyAsync(MechanicEffect effect, EffectContext context, CancellationToken ct)
    {
        if (effect is not CreatePlayerEffect create)
            throw new ArgumentException("Ожидался CreatePlayerEffect.", nameof(effect));
        var players = context.Players ?? throw new InvalidOperationException("Таблица players не подключена.");

        var playerId = await players.GetNextIdAsync(ct);
        var (raw, hash, prefix) = ApiKeyHasher.Generate();
        await players.CreateAsync(
            playerId,
            create.DisplayName,
            checked((long)create.Ship.Value),
            hash,
            prefix,
            ct);
        context.CreatedPlayerKeys.Add((playerId, raw));
    }
}
