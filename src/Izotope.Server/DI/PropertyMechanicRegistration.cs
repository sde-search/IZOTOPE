using Izotope.Core.Blueprints;
using Izotope.Server.Features.Properties.Mechanics;
using Izotope.Server.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.DI;

/// <summary>Авторегистрация всех реализаций <see cref="IGameMechanic"/> из сборки сервера.</summary>
public static class PropertyMechanicRegistration
{
    public static IServiceCollection AddPropertyMechanics(this IServiceCollection services)
    {
        var assembly = typeof(SpeedMechanic).Assembly;
        foreach (var type in assembly.GetTypes())
        {
            if (type.IsAbstract || type.IsInterface)
                continue;
            if (!typeof(IGameMechanic).IsAssignableFrom(type))
                continue;
            services.AddSingleton(typeof(IGameMechanic), type);
        }

        services.AddSingleton<PropertyMechanics>();
        return services;
    }
}
