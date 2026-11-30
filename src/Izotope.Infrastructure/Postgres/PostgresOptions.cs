namespace Izotope.Infrastructure.Postgres;

/// <summary>
/// Настройки подключения к PostgreSQL.
/// Читаются из конфигурации (appsettings.json / переменные окружения).
/// </summary>
public sealed class PostgresOptions
{
    /// <summary>Строка подключения к PostgreSQL.</summary>
    public string ConnectionString { get; set; } = string.Empty;
}