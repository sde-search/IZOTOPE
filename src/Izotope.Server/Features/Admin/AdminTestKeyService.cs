using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Features.Admin;

/// <summary>
/// Новый игрок в izotope_test с ключом izo_… Корабль — тот же, что у стартового 1001.
/// </summary>
public sealed class AdminTestKeyService
{
    public const long StarterPlayerId = 1001;

    private readonly PlayerRepository _players;

    public AdminTestKeyService(PlayerRepository players)
    {
        _players = players;
    }

    public static AdminTestKeyService? TryCreate(
        string? envFilePath = null,
        IEnumerable<string>? fallbackPaths = null)
    {
        var cs = TestEnvConnectionString.Resolve(envFilePath, fallbackPaths);
        if (string.IsNullOrWhiteSpace(cs))
            return null;
        return new AdminTestKeyService(new PlayerRepository(cs));
    }

    public async Task<(AdminTestKeyCreated? Created, string? Error)> CreateAsync(
        CancellationToken ct = default)
    {
        var starter = await _players.FindByIdAsync(StarterPlayerId, ct);
        if (starter is null)
            return (null, "В test-БД нет игрока 1001 — сначала сгенерируйте мир.");

        var playerId = await _players.GetNextIdAsync(ct);
        var (raw, hash, prefix) = ApiKeyHasher.Generate();
        var name = "Тест " + playerId;
        await _players.CreateAsync(playerId, name, starter.ShipEntityId, hash, prefix, ct);
        return (new AdminTestKeyCreated(playerId, name, starter.ShipEntityId, raw, prefix), null);
    }
}
