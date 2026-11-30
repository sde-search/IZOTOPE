using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Infrastructure.TigerBeetle;

/// <summary>
/// Регистрирует сервисы TigerBeetle в DI-контейнере.
/// </summary>
public static class TigerBeetleServiceRegistration
{
    /// <summary>
    /// Добавляет <see cref="TigerBeetleLedgerService"/> в DI как singleton.
    /// </summary>
    public static IServiceCollection AddTigerBeetleInfrastructure(
        this IServiceCollection services,
        string address)
    {
        if (string.IsNullOrWhiteSpace(address))
            throw new ArgumentException("TigerBeetle address is required", nameof(address));

        services.AddSingleton(new TigerBeetleLedgerService(address));
        return services;
    }
}