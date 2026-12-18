using System.Reflection;

namespace Izotope.Core.Tests.ArchitectureTests;

/// <summary>
/// Автоматически проверяет изоляцию вертикальных срезов:
/// классы внутри Features/&lt;FeatureA&gt; не должны ссылаться на типы из Features/&lt;FeatureB&gt;.
/// Все подпространства имён Izotope.Server.Features.* обнаруживаются динамически через рефлексию.
/// </summary>
public sealed class FeatureIsolationTests
{
    private static readonly Assembly ServerAssembly = typeof(Izotope.Server.DI.TurnPhaseRegistrar).Assembly;

    /// <summary>
    /// Префикс пространства имён для всех фич.
    /// </summary>
    private const string FeaturesNamespacePrefix = "Izotope.Server.Features.";

    [Fact]
    public void Features_should_not_reference_each_other()
    {
        // 1. Динамически собираем все типы под Izotope.Server.Features.*
        var featureTypes = ServerAssembly.GetTypes()
            .Where(t => t.Namespace != null &&
                        t.Namespace.StartsWith(FeaturesNamespacePrefix, StringComparison.Ordinal))
            .ToList();

        Assert.NotEmpty(featureTypes);

        // 2. Группируем по имени фичи (сегмент пространства имён после "Features.")
        var typesByFeature = featureTypes
            .GroupBy(t => ExtractFeatureName(t.Namespace!))
            .ToDictionary(g => g.Key, g => g.ToList());

        var featureNames = typesByFeature.Keys.OrderBy(n => n).ToList();
        Assert.True(featureNames.Count >= 2,
            $"Expected at least 2 features for a meaningful isolation test, found: {string.Join(", ", featureNames)}");

        // 3. Для каждой пары фич проверяем, что типы одной фичи не ссылаются на типы другой
        var violations = new List<string>();
        var checkedPairs = new List<string>();

        foreach (var (featureName, types) in typesByFeature)
        {
            foreach (var type in types)
            {
                var referencedTypes = GetAllReferencedTypes(type);

                foreach (var referencedType in referencedTypes)
                {
                    // Пропускаем типы вне Features (framework, Core, Infrastructure)
                    if (referencedType.Namespace == null ||
                        referencedType.Assembly != ServerAssembly ||
                        !referencedType.Namespace.StartsWith(FeaturesNamespacePrefix, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var referencedFeatureName = ExtractFeatureName(referencedType.Namespace);

                    // Ссылка на собственную фичу допустима
                    if (referencedFeatureName == featureName)
                        continue;

                    violations.Add(
                        $"Type '{type.FullName}' references '{referencedType.FullName}' " +
                        $"from feature '{referencedFeatureName}'. " +
                        $"Feature '{featureName}' must not depend on feature '{referencedFeatureName}'.");
                }
            }
        }

        // Логируем список проверенных пар для прозрачности
        for (var i = 0; i < featureNames.Count; i++)
        {
            for (var j = i + 1; j < featureNames.Count; j++)
            {
                checkedPairs.Add($"  {featureNames[i]} <-> {featureNames[j]}");
            }
        }

        Assert.Empty(violations);
    }

    /// <summary>
    /// Извлекает имя фичи из пространства имён вида Izotope.Server.Features.&lt;FeatureName&gt;.*
    /// </summary>
    private static string ExtractFeatureName(string ns)
    {
        var afterPrefix = ns.AsSpan(FeaturesNamespacePrefix.Length);
        var dotIndex = afterPrefix.IndexOf('.');
        if (dotIndex < 0)
            return afterPrefix.ToString();

        var first = afterPrefix[..dotIndex].ToString();
        if (!string.Equals(first, "Mechanics", StringComparison.Ordinal))
            return first;

        // Features.Mechanics.<Name>: каждый механизм — отдельный срез, а не общий "Mechanics".
        var rest = afterPrefix[(dotIndex + 1)..];
        var nextDot = rest.IndexOf('.');
        var sub = nextDot >= 0 ? rest[..nextDot].ToString() : rest.ToString();
        return "Mechanics/" + sub;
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