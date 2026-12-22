using System.Reflection;
using Izotope.Core.Constants;
using Izotope.Core.Simulation;

namespace Izotope.Core.Tests.ArchitectureTests;

/// <summary>Проверяет строгие типы легаси-контракта ITurnPhase (issue #100).</summary>
public sealed class LegacyTurnContractTests
{
    [Fact]
    public void TransferOperation_flags_is_enum()
    {
        var property = typeof(TransferOperation).GetProperty(nameof(TransferOperation.Flags));
        Assert.NotNull(property);
        Assert.True(property!.PropertyType.IsEnum);
        Assert.Equal(typeof(TransferOperationFlags), property.PropertyType);
        Assert.True(typeof(TransferOperationFlags).GetCustomAttribute<FlagsAttribute>() != null);
    }

    [Fact]
    public void MetadataChange_entity_id_is_strong_entity_id()
    {
        var property = typeof(MetadataChange).GetProperty(nameof(MetadataChange.EntityId));
        Assert.NotNull(property);
        Assert.Equal(typeof(EntityId), property!.PropertyType);
    }

    [Fact]
    public void Legacy_turn_types_are_public_and_in_core_simulation()
    {
        foreach (var type in new[]
                 {
                     typeof(ITurnPhase),
                     typeof(TurnContext),
                     typeof(ExecutionPlan),
                     typeof(TransferOperation),
                     typeof(MetadataChange),
                     typeof(TransferOperationFlags),
                 })
        {
            Assert.Equal("Izotope.Core.Simulation", type.Namespace);
            Assert.True(type.IsPublic);
        }
    }
}
