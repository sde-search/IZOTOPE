using System.Reflection;

namespace Izotope.Core.Tests.ArchitectureTests;

/// <summary>
/// Автоматически проверяет, что сборка Izotope.Core
/// не ссылается на Izotope.Infrastructure, Izotope.Server и библиотеки БД.
/// </summary>
public sealed class NoForbiddenReferencesTests
{
    private static readonly Assembly CoreAssembly = typeof(Izotope.Core.Constants.EntityId).Assembly;

    private static readonly HashSet<string> ForbiddenAssemblyPatterns =
    [
        "Izotope.Infrastructure",
        "Izotope.Server",
        "Npgsql",
        "TigerBeetle"
    ];

    [Fact]
    public void Core_assembly_should_not_reference_forbidden_assemblies()
    {
        var referencedAssemblies = CoreAssembly.GetReferencedAssemblies()
            .Select(a => a.Name)
            .ToList();

        var violations = ForbiddenAssemblyPatterns
            .Where(forbidden => referencedAssemblies.Any(
                refName => refName != null && refName.StartsWith(forbidden, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        Assert.Empty(violations);
    }

    [Fact]
    public void Core_assembly_should_only_depend_on_framework_and_system_libraries()
    {
        var referencedAssemblies = CoreAssembly.GetReferencedAssemblies()
            .Select(a => a.Name)
            .ToList();

        // Core should only reference System.*, Microsoft.* (framework), and nothing custom
        var customRefs = referencedAssemblies
            .Where(name => name != null &&
                           !name.StartsWith("System", StringComparison.OrdinalIgnoreCase) &&
                           !name.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase) &&
                           !name.StartsWith("NETStandard", StringComparison.OrdinalIgnoreCase))
            .ToList();

        // Izotope.Core may reference itself, but nothing else custom
        var unexpectedRefs = customRefs
            .Where(name => name != null && name != "Izotope.Core")
            .ToList();

        Assert.Empty(unexpectedRefs);
    }
}