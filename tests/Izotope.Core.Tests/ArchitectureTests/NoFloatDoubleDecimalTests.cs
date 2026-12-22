using System.Reflection;

namespace Izotope.Core.Tests.ArchitectureTests;

/// <summary>
/// Автоматически проверяет, что в сборке Izotope.Core нет float/double/decimal
/// в полях, свойствах, параметрах, возвращаемых типах, generic-аргументах и локальных переменных.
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

    private const BindingFlags AllMembers = BindingFlags.Public | BindingFlags.NonPublic |
                                            BindingFlags.Instance | BindingFlags.Static;

    [Fact]
    public void Core_assembly_should_not_contain_float_fields()
    {
        var violations = CoreAssembly.GetTypes()
            .SelectMany(t => t.GetFields(AllMembers))
            .Where(f => ContainsForbiddenType(f.FieldType))
            .Select(f => $"Field '{f.DeclaringType?.Name}.{f.Name}' is of type {f.FieldType}")
            .ToList();

        Assert.Empty(violations);
    }

    [Fact]
    public void Core_assembly_should_not_contain_float_properties()
    {
        var violations = CoreAssembly.GetTypes()
            .SelectMany(t => t.GetProperties(AllMembers))
            .Where(p => ContainsForbiddenType(p.PropertyType))
            .Select(p => $"Property '{p.DeclaringType?.Name}.{p.Name}' is of type {p.PropertyType}")
            .ToList();

        Assert.Empty(violations);
    }

    [Fact]
    public void Core_assembly_should_not_contain_float_method_parameters()
    {
        var methods = CoreAssembly.GetTypes()
            .SelectMany(t => t.GetMethods(AllMembers).Cast<MethodBase>().Concat(t.GetConstructors(AllMembers)));
        var violations = methods
            .SelectMany(m => m.GetParameters()
                .Where(p => ContainsForbiddenType(p.ParameterType))
                .Select(p => $"Method '{m.DeclaringType?.Name}.{m.Name}' has parameter '{p.Name}' of type {p.ParameterType}"))
            .ToList();

        Assert.Empty(violations);
    }

    [Fact]
    public void Core_assembly_should_not_contain_float_return_types()
    {
        var violations = CoreAssembly.GetTypes()
            .SelectMany(t => t.GetMethods(AllMembers | BindingFlags.DeclaredOnly))
            .Where(m => m.ReturnType != typeof(void) && ContainsForbiddenType(m.ReturnType))
            .Select(m => $"Method '{m.DeclaringType?.Name}.{m.Name}' returns type {m.ReturnType}")
            .ToList();

        Assert.Empty(violations);
    }

    [Fact]
    public void Core_assembly_should_not_contain_float_local_variables()
    {
        var violations = new List<string>();
        foreach (var type in CoreAssembly.GetTypes())
        {
            foreach (var method in type.GetMethods(AllMembers | BindingFlags.DeclaredOnly)
                         .Cast<MethodBase>()
                         .Concat(type.GetConstructors(AllMembers | BindingFlags.DeclaredOnly)))
            {
                MethodBody? body;
                try
                {
                    body = method.GetMethodBody();
                }
                catch (InvalidOperationException)
                {
                    continue;
                }

                if (body == null)
                    continue;
                foreach (var local in body.LocalVariables)
                {
                    if (ContainsForbiddenType(local.LocalType))
                        violations.Add(
                            $"Local variable in '{type.Name}.{method.Name}' has type {local.LocalType}");
                }
            }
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
