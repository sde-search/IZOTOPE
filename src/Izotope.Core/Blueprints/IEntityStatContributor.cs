namespace Izotope.Core.Blueprints;

/// <summary>
/// Независимый контрибьютор характеристик сущности.
/// Новые модули (расщепитель, клонилка, трюм, щит) добавляются как отдельные реализации
/// этого интерфейса без изменения существующих расчётов.
/// </summary>
public interface IEntityStatContributor
{
    void Apply(SlotNode root, MaterialTraitRegistry traits, EntityComputedStatsBuilder stats);
}
