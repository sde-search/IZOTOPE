using System.Reflection;
using Izotope.Core.Simulation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Izotope.Server.DI;

/// <summary>
/// Автоматически регистрирует все реализации <see cref="ITurnPhase"/> в DI-контейнере.
/// Регистрация происходит при старте приложения через сканирование сборок.
/// Порядок выполнения фаз задаётся атрибутом <see cref="TurnPhaseOrderAttribute"/>.
/// </summary>
public static class TurnPhaseRegistrar
{
    /// <summary>
    /// Сканирует указанные сборки на предмет классов, реализующих <see cref="ITurnPhase"/>,
    /// и регистрирует их в DI с учетом порядка, заданного <see cref="TurnPhaseOrderAttribute"/>.
    /// </summary>
    /// <param name="services">Коллекция сервисов DI.</param>
    /// <param name="assemblies">Сборки для сканирования. Если не указаны — сканируется сборка, вызывающая метод.</param>
    /// <returns>Коллекция сервисов для цепочки.</returns>
    public static IServiceCollection AddTurnPhasesFromAssemblies(
        this IServiceCollection services,
        params Assembly[] assemblies)
    {
        if (assemblies.Length == 0)
        {
            assemblies = [Assembly.GetCallingAssembly()];
        }

        var phaseType = typeof(ITurnPhase);

        var phaseImplementations = assemblies
            .SelectMany(a => a.GetExportedTypes())
            .Where(t => t.IsClass && !t.IsAbstract && phaseType.IsAssignableFrom(t))
            .Select(t => new
            {
                Type = t,
                Order = t.GetCustomAttribute<TurnPhaseOrderAttribute>()?.Order ?? int.MaxValue
            })
            .OrderBy(x => x.Order)
            .ToList();

        foreach (var phase in phaseImplementations)
        {
            services.TryAddScoped(phaseType, phase.Type);
        }

        return services;
    }

    /// <summary>
    /// Возвращает список зарегистрированных фаз, отсортированный по порядку выполнения.
    /// Используется в TurnRunner для последовательного выполнения.
    /// </summary>
    /// <param name="serviceProvider">Провайдер сервисов.</param>
    /// <returns>Упорядоченный список фаз.</returns>
    public static IEnumerable<ITurnPhase> ResolveOrderedTurnPhases(IServiceProvider serviceProvider)
    {
        var phases = serviceProvider.GetServices<ITurnPhase>();

        return phases
            .Select(p => new
            {
                Phase = p,
                Order = p.GetType().GetCustomAttribute<TurnPhaseOrderAttribute>()?.Order ?? int.MaxValue
            })
            .OrderBy(x => x.Order)
            .Select(x => x.Phase);
    }
}