using System.Reflection;

namespace Izotope.Core.Tests.ArchitectureTests;

/// <summary>
/// Автоматически проверяет, что в сборке Izotope.Core
/// нет полей, свойств и параметров типов float, double, decimal.
/// </summary>
public sealed class NoFloatDoubleDecimalTests
{
    private static readonly Assembly CoreAssembly = typeof(Izotope.Core.Constants.EntityId).Assembly;

    private static readonly HashSet<Type> ForbiddenTypes =
    [
        typeof(float),
        typeof(double),
        typeof(decimal)
    ];

    [Fact]
    public void Core_assembly_should_not_contain_float_fields()
    {
        var violations = CoreAssembly.GetTypes()
            .SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.NonPublic |
                                          BindingFlags.Instance | BindingFlags.Static))
            .Where(f => ForbiddenTypes.Contains(f.FieldType))
            .Select(f => $"Field '{f.DeclaringType?.Name}.{f.Name}' is of type {f.FieldType.Name}")
            .ToList();

        Assert.Empty(violations);
    }

    [Fact]
    public void Core_assembly_should_not_contain_float_properties()
    {
        var violations = CoreAssembly.GetTypes()
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.NonPublic |
                                              BindingFlags.Instance | BindingFlags.Static))
            .Where(p => ForbiddenTypes.Contains(p.PropertyType))
            .Select(p => $"Property '{p.DeclaringType?.Name}.{p.Name}' is of type {p.PropertyType.Name}")
            .ToList();

        Assert.Empty(violations);
    }

    [Fact]
    public void Core_assembly_should_not_contain_float_method_parameters()
    {
        var violations = CoreAssembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic |
                                           BindingFlags.Instance | BindingFlags.Static))
            .SelectMany(m => m.GetParameters()
                .Where(p => ForbiddenTypes.Contains(p.ParameterType))
                .Select(p => $"Method '{m.DeclaringType?.Name}.{m.Name}({string.Join(", ", m.GetParameters().Select(x => x.ParameterType.Name))})' has parameter '{p.Name}' of type {p.ParameterType.Name}"))
            .ToList();

        Assert.Empty(violations);
    }

    [Fact]
    public void Core_assembly_should_not_contain_float_return_types()
    {
        var violations = CoreAssembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic |
                                           BindingFlags.Instance | BindingFlags.Static |
                                           BindingFlags.DeclaredOnly))
            .Where(m => m.ReturnType != typeof(void) && ForbiddenTypes.Contains(m.ReturnType))
            .Select(m => $"Method '{m.DeclaringType?.Name}.{m.Name}' returns type {m.ReturnType.Name}")
            .ToList();

        Assert.Empty(violations);
    }

    [Fact]
    public void Genesis_WorldGenerator_should_not_use_floating_point_types()
    {
        var type = typeof(Izotope.Genesis.WorldGenerator);
        var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        var fieldViolations = type.GetFields(flags)
            .Where(f => ContainsForbiddenType(f.FieldType))
            .Select(f => $"Field '{f.Name}' uses floating-point type '{f.FieldType}'")
            .ToList();

        Assert.Empty(fieldViolations);
    }

    private static bool ContainsForbiddenType(Type type)
    {
        if (ForbiddenTypes.Contains(type))
            return true;
        if (type.IsArray)
            return ContainsForbiddenType(type.GetElementType()!);
        if (type.IsGenericType)
            return type.GetGenericArguments().Any(ContainsForbiddenType);
        return false;
    }
}