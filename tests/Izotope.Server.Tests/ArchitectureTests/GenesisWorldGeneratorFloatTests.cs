using System.Reflection;

namespace Izotope.Server.Tests.ArchitectureTests;

/// <summary>
/// Проверяет, что Izotope.Genesis.WorldGenerator не использует типы с плавающей точкой
/// в полях, свойствах, параметрах, возвращаемых типах и локальных переменных.
/// </summary>
public sealed class GenesisWorldGeneratorFloatTests
{
    private static readonly HashSet<Type> ForbiddenTypes =
    [
        typeof(float),
        typeof(double),
        typeof(decimal)
    ];

    [Fact]
    public void Genesis_WorldGenerator_should_not_use_floating_point_types()
    {
        var type = typeof(Izotope.Genesis.WorldGenerator);
        var flags = BindingFlags.Public | BindingFlags.NonPublic |
                    BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        var violations = type.GetFields(flags)
            .Where(f => ContainsForbiddenType(f.FieldType))
            .Select(f => $"Field '{f.Name}' uses forbidden type '{f.FieldType}'")
            .ToList();

        violations.AddRange(type.GetProperties(flags)
            .Where(p => ContainsForbiddenType(p.PropertyType))
            .Select(p => $"Property '{p.Name}' uses forbidden type '{p.PropertyType}'"));

        var methods = type.GetMethods(flags).Cast<MethodBase>().Concat(type.GetConstructors(flags));
        foreach (var method in methods)
        {
            violations.AddRange(method.GetParameters()
                .Where(p => ContainsForbiddenType(p.ParameterType))
                .Select(p => $"Method '{method.Name}' parameter '{p.Name}' uses forbidden type '{p.ParameterType}'"));
            if (method is MethodInfo info && info.ReturnType != typeof(void)
                && ContainsForbiddenType(info.ReturnType))
            {
                violations.Add($"Method '{method.Name}' returns forbidden type '{info.ReturnType}'");
            }

            var body = method.GetMethodBody();
            if (body == null)
                continue;
            violations.AddRange(body.LocalVariables
                .Where(local => ContainsForbiddenType(local.LocalType))
                .Select(local => $"Local in '{method.Name}' uses forbidden type '{local.LocalType}'"));
        }

        Assert.Empty(violations);
    }

    private static bool ContainsForbiddenType(Type? type)
    {
        if (type == null)
            return false;
        if (ForbiddenTypes.Contains(type))
            return true;
        if (type.HasElementType)
            return ContainsForbiddenType(type.GetElementType());
        if (type.IsGenericType)
            return type.GetGenericArguments().Any(ContainsForbiddenType);
        return false;
    }
}
