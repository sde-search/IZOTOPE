using System.Reflection;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.DI;

/// <summary>
/// Авторегистрация <c>Map*</c> с одним аргументом <see cref="IEndpointRouteBuilder"/>.
/// Админка с <c>allowAutoKey</c> в Program остаётся явной.
/// </summary>
public static class EndpointMapper
{
    // Issue #10: новая MapXyzEndpoints в Features подхватывается без правки Program.cs
    public static IReadOnlyList<MethodInfo> Discover(Assembly assembly, EndpointHost host)
    {
        var found = new List<MethodInfo>();
        foreach (var type in assembly.GetTypes())
        {
            if (!type.IsClass)
                continue;
            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Static))
            {
                if (!IsCandidate(method))
                    continue;
                if (method.GetCustomAttribute<EndpointMapIgnoreAttribute>() != null)
                    continue;
                var declared = method.GetCustomAttribute<EndpointMapAttribute>()?.Host
                    ?? EndpointHost.Game;
                if ((declared & host) != host)
                    continue;
                found.Add(method);
            }
        }

        return found
            .OrderBy(method => method.DeclaringType?.FullName, StringComparer.Ordinal)
            .ThenBy(method => method.Name, StringComparer.Ordinal)
            .ToList();
    }

    public static IEndpointRouteBuilder MapDiscoveredEndpoints(
        this IEndpointRouteBuilder app,
        EndpointHost host)
    {
        foreach (var method in Discover(typeof(EndpointMapper).Assembly, host))
            method.Invoke(null, [app]);
        return app;
    }

    private static bool IsCandidate(MethodInfo method)
    {
        if (!method.Name.StartsWith("Map", StringComparison.Ordinal))
            return false;
        var parameters = method.GetParameters();
        return parameters.Length == 1
            && typeof(IEndpointRouteBuilder).IsAssignableFrom(parameters[0].ParameterType);
    }
}
