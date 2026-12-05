using Izotope.Core.Constants;

namespace Izotope.Core.Tests;

/// <summary>
/// Тесты детерминированного генератора TransferId для TigerBeetle.
/// </summary>
public sealed class DeterministicTransferIdTests
{
    [Fact]
    public void FromKey_is_deterministic_for_same_key_and_step()
    {
        var id1 = DeterministicTransferId.FromKey("signal:scan_pulse:1001:abc-123", 0);
        var id2 = DeterministicTransferId.FromKey("signal:scan_pulse:1001:abc-123", 0);

        Assert.Equal(id1, id2);
        Assert.NotEqual(UInt128.Zero, id1);
        Assert.NotEqual(UInt128.MaxValue, id1);
    }

    [Fact]
    public void FromKey_produces_distinct_ids_for_different_steps_and_keys()
    {
        var step0 = DeterministicTransferId.FromKey("op:1", 0);
        var step1 = DeterministicTransferId.FromKey("op:1", 1);
        var other = DeterministicTransferId.FromKey("op:2", 0);

        Assert.NotEqual(step0, step1);
        Assert.NotEqual(step0, other);
        Assert.NotEqual(step1, other);
    }

    [Fact]
    public void BuildTurnOperationKey_is_unique_per_turn_phase_entity_and_operation()
    {
        var ship1 = new EntityId(1001);
        var ship2 = new EntityId(1002);

        var k1 = DeterministicTransferId.BuildTurnOperationKey(10, 100, ship1, "flight-burn");
        var k2 = DeterministicTransferId.BuildTurnOperationKey(11, 100, ship1, "flight-burn");
        var k3 = DeterministicTransferId.BuildTurnOperationKey(10, 200, ship1, "idle-harvest");
        var k4 = DeterministicTransferId.BuildTurnOperationKey(10, 100, ship2, "flight-burn");

        var set = new HashSet<UInt128>
        {
            DeterministicTransferId.FromKey(k1, 0),
            DeterministicTransferId.FromKey(k2, 0),
            DeterministicTransferId.FromKey(k3, 0),
            DeterministicTransferId.FromKey(k4, 0),
        };

        Assert.Equal(4, set.Count);
    }
}
