using Izotope.Core.Blueprints;
using Izotope.Core.Mechanics;
using Izotope.Server.Features.Properties.Mechanics;
using Izotope.Server.Services;
using Izotope.Infrastructure.Mechanics;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.DI;

/// <summary>Авторегистрация всех реализаций <see cref="IMechanic"/> из сборки сервера.</summary>
public static class PropertyMechanicRegistration
{
    public static IServiceCollection AddPropertyMechanics(this IServiceCollection services)
    {
        var assembly = typeof(SpeedMechanic).Assembly;
        foreach (var type in assembly.GetTypes())
        {
            if (type.IsAbstract || type.IsInterface)
                continue;
            if (!typeof(IMechanic).IsAssignableFrom(type))
                continue;
            services.AddSingleton(typeof(IMechanic), type);
        }

        services.AddSingleton<PropertyMechanics>();
        services.AddSingleton<MechanicRegistry>();
        services.AddSingleton<EffectExecutor>();

        var infrastructure = typeof(TransferEffectHandler).Assembly;
        foreach (var type in infrastructure.GetTypes())
        {
            if (type.IsAbstract || type.IsInterface || !typeof(IEffectHandler).IsAssignableFrom(type))
                continue;
            services.AddSingleton(typeof(IEffectHandler), type);
        }

        return services;
    }
}
