namespace Izotope.Core.Blueprints;

/// <summary>
/// Чистый калькулятор ТТХ сущности: прогоняет рекурсивное дерево слотов
/// через все подключённые IEntityStatContributor.
/// </summary>
public sealed class EntityStatsCalculator
{
    public static EntityStatsCalculator Default { get; } = new(
        MaterialTraitRegistry.Default,
        [
            new MassAndPropulsionContributor(),
            new TankCapacityContributor(),
            new ScannerSpecContributor(),
            new FuelEfficiencyContributor(),
        ]);

    private readonly MaterialTraitRegistry _traits;
    private readonly IReadOnlyList<IEntityStatContributor> _contributors;

    public EntityStatsCalculator(
        MaterialTraitRegistry traits,
        IEnumerable<IEntityStatContributor> contributors)
    {
        _traits = traits;
        _contributors = contributors.ToList();
    }

    public EntityComputedStats Calculate(SlotNode root)
    {
        var builder = new EntityComputedStatsBuilder();
        foreach (var contributor in _contributors)
            contributor.Apply(root, _traits, builder);
        return builder.Build();
    }
}
