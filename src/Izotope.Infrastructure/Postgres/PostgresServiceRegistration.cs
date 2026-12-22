using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Регистрирует сервисы PostgreSQL в DI-контейнере.
/// </summary>
public static class PostgresServiceRegistration
{
    /// <summary>
    /// Добавляет <see cref="SchemaInitializer"/>, <see cref="WorldRepository"/>,
    /// <see cref="PlayerRepository"/> и <see cref="CivilizationProfileRepository"/> в DI как singleton'ы.
    /// </summary>
    public static IServiceCollection AddPostgresInfrastructure(
        this IServiceCollection services,
        string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new ArgumentException("Connection string is required", nameof(connectionString));

        services.AddSingleton(new SchemaInitializer(connectionString));
        services.AddSingleton(new WorldRepository(connectionString));
        services.AddSingleton(new PlayerRepository(connectionString));
        services.AddSingleton(new CivilizationProfileRepository(connectionString));

        return services;
    }
}