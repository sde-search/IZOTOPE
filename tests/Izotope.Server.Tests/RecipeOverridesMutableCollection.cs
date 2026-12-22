using Xunit;

namespace Izotope.Server.Tests;

/// <summary>
/// Реестр рецептов статический: тесты, меняющие рецепты, идут отдельно от остальных,
/// иначе чужие переопределения попадут в проверки сохранения.
/// </summary>
[CollectionDefinition("RecipeOverridesMutable", DisableParallelization = true)]
public class RecipeOverridesMutableCollection
{
}
