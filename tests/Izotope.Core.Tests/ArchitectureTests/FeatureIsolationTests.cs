using System.Reflection;

namespace Izotope.Core.Tests.ArchitectureTests;

/// <summary>
/// Автоматически проверяет, что классы внутри одной папки Features/&lt;FeatureA&gt;
/// не ссылаются на типы из другой папки Features/&lt;FeatureB&gt;.
/// </summary>
public sealed class FeatureIsolationTests
{
    private static readonly Assembly ServerAssembly = typeof(Izotope.Server.DI.TurnPhaseRegistrar).Assembly;

    [Fact]
    public void Features_should_not_reference_each_other()
    {
        // 1. Collect all types in Izotope.Server.Features.* namespaces
        var featureTypes = ServerAssembly.GetTypes()
            .Where(t => t.Namespace != null &&
                        t.Namespace.StartsWith("Izotope.Server.Features", StringComparison.Ordinal))
            .ToList();

        // 2. Group by feature name (e.g., "Izotope.Server.Features.Mining" -> "Mining")
        var typesByFeature = featureTypes
            .GroupBy(t =>
            {
                var ns = t.Namespace!;
                var parts = ns.Split('.');
                // parts = ["Izotope", "Server", "Features", "FeatureName", ...]
                return parts.Length >= 4 ? parts[3] : "Unknown";
            })
            .ToDictionary(g => g.Key, g => g.ToList());

        // 3. For each feature's types, check they only reference types in their own feature
        var violations = new List<string>();

        foreach (var (featureName, types) in typesByFeature)
        {
            foreach (var type in types)
            {
                var referencedTypes = GetAllReferencedTypes(type);

                foreach (var referencedType in referencedTypes)
                {
                    // Skip self, framework types, and Core/Infrastructure types
                    if (referencedType.Namespace == null ||
                        referencedType.Assembly != ServerAssembly ||
                        !referencedType.Namespace.StartsWith("Izotope.Server.Features", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    // Determine which feature the referenced type belongs to
                    var refNsParts = referencedType.Namespace.Split('.');
                    var refFeature = refNsParts.Length >= 4 ? refNsParts[3] : "Unknown";

                    if (refFeature != featureName)
                    {
                        violations.Add(
                            $"Type '{type.FullName}' references '{referencedType.FullName}' " +
                            $"from feature '{refFeature}'. Feature '{featureName}' must not " +
                            $"depend on feature '{refFeature}'.");
                    }
                }
            }
        }

        Assert.Empty(violations);
    }

    /// <summary>
    /// Собирает все типы, на которые прямо ссылается данный тип.
    /// Проверяет: базовый тип, поля, свойства, параметры конструкторов и методов,
    /// возвращаемые типы методов.
    /// </summary>
    private static HashSet<Type> GetAllReferencedTypes(Type type)
    {
        var referenced = new HashSet<Type>();

        // Base type
        if (type.BaseType != null && type.BaseType != typeof(object) && type.BaseType != typeof(ValueType))
        {
            referenced.Add(type.BaseType);
        }

        var flags = BindingFlags.Public | BindingFlags.NonPublic |
                    BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        // Fields
        foreach (var field in type.GetFields(flags))
        {
            if (!field.FieldType.IsPrimitive && field.FieldType != typeof(string))
                referenced.Add(field.FieldType);
        }

        // Properties
        foreach (var prop in type.GetProperties(flags))
        {
            if (!prop.PropertyType.IsPrimitive && prop.PropertyType != typeof(string))
                referenced.Add(prop.PropertyType);
        }

        // Constructor parameters
        foreach (var ctor in type.GetConstructors(flags))
        {
            foreach (var param in ctor.GetParameters())
            {
                if (!param.ParameterType.IsPrimitive && param.ParameterType != typeof(string))
                    referenced.Add(param.ParameterType);
            }
        }

        // Method parameters and return types
        foreach (var method in type.GetMethods(flags))
        {
            if (!method.ReturnType.IsPrimitive && method.ReturnType != typeof(void) && method.ReturnType != typeof(string))
                referenced.Add(method.ReturnType);

            foreach (var param in method.GetParameters())
            {
                if (!param.ParameterType.IsPrimitive && param.ParameterType != typeof(string))
                    referenced.Add(param.ParameterType);
            }
        }

        return referenced;
    }
}