namespace Izotope.Core.Blueprints;

/// <summary>Свойство, включённое в чертёж, вместе с весами этого чертежа.</summary>
public sealed class BlueprintPropertyUse
{
    public required string PropertyId { get; init; }
    public required IReadOnlyList<PropertyWeight> Weights { get; init; }

    /// <summary>Ячейки чертежа, которые кормят это свойство. Пусто — читать по ролям свойства.</summary>
    public IReadOnlyList<int> NodeIds { get; init; } = [];
}
