using Izotope.Core.Constants;

namespace Izotope.Core.Tests;

/// <summary>
/// Тесты для проверки детерминированного преобразования EntityId + LedgerId → AccountId → обратно.
/// </summary>
public sealed class AccountIdRoundTripTests
{
    [Fact]
    public void From_and_back_zero_values()
    {
        var entityId = EntityId.Zero;
        var ledgerId = LedgerId.Zero;

        var accountId = AccountId.From(entityId, ledgerId);

        var extractedEntityId = accountId.GetEntityId();
        var extractedLedgerId = accountId.GetLedgerId();

        Assert.Equal(entityId, extractedEntityId);
        Assert.Equal(ledgerId, extractedLedgerId);
    }

    [Fact]
    public void From_and_back_typical_values()
    {
        var entityId = new EntityId(42);
        var ledgerId = new LedgerId(7);

        var accountId = AccountId.From(entityId, ledgerId);

        var extractedEntityId = accountId.GetEntityId();
        var extractedLedgerId = accountId.GetLedgerId();

        Assert.Equal(entityId, extractedEntityId);
        Assert.Equal(ledgerId, extractedLedgerId);
    }

    [Fact]
    public void From_and_back_max_entityId()
    {
        var entityId = new EntityId(ulong.MaxValue);
        var ledgerId = new LedgerId(1);

        var accountId = AccountId.From(entityId, ledgerId);

        var extractedEntityId = accountId.GetEntityId();
        var extractedLedgerId = accountId.GetLedgerId();

        Assert.Equal(entityId, extractedEntityId);
        Assert.Equal(ledgerId, extractedLedgerId);
    }

    [Fact]
    public void From_and_back_max_ledgerId()
    {
        var entityId = new EntityId(1);
        var ledgerId = new LedgerId(uint.MaxValue);

        var accountId = AccountId.From(entityId, ledgerId);

        var extractedEntityId = accountId.GetEntityId();
        var extractedLedgerId = accountId.GetLedgerId();

        Assert.Equal(entityId, extractedEntityId);
        Assert.Equal(ledgerId, extractedLedgerId);
    }

    [Fact]
    public void From_and_back_both_max()
    {
        var entityId = new EntityId(ulong.MaxValue);
        var ledgerId = new LedgerId(uint.MaxValue);

        var accountId = AccountId.From(entityId, ledgerId);

        var extractedEntityId = accountId.GetEntityId();
        var extractedLedgerId = accountId.GetLedgerId();

        Assert.Equal(entityId, extractedEntityId);
        Assert.Equal(ledgerId, extractedLedgerId);
    }

    [Fact]
    public void From_and_back_large_values_alternating_bits()
    {
        // entityId с перемежающимися битами: 0xAAAAAAAAAAAAAAAA
        var entityId = new EntityId(0xAAAAAAAAAAAAAAAA);
        // ledgerId с перемежающимися битами: 0xAAAA5555
        var ledgerId = new LedgerId(0xAAAA5555);

        var accountId = AccountId.From(entityId, ledgerId);

        var extractedEntityId = accountId.GetEntityId();
        var extractedLedgerId = accountId.GetLedgerId();

        Assert.Equal(entityId, extractedEntityId);
        Assert.Equal(ledgerId, extractedLedgerId);
    }

    [Fact]
    public void AccountId_formula_no_bit_overlap()
    {
        // Убеждаемся, что entityId и ledgerId не перекрываются в AccountId:
        // entityId в старших 64 битах, ledgerId в младших 32 битах.
        var entityId = new EntityId(ulong.MaxValue);
        var ledgerId = new LedgerId(uint.MaxValue);

        var accountId = AccountId.From(entityId, ledgerId);

        // Проверяем, что младшие 32 бита — это ledgerId
        var lowBits = (uint)(accountId.Value & 0xFFFFFFFF);
        Assert.Equal(uint.MaxValue, lowBits);

        // Проверяем, что старшие 64 бита — это entityId
        var highBits = (ulong)(accountId.Value >> 32);
        Assert.Equal(ulong.MaxValue, highBits);
    }

    [Fact]
    public void AccountId_deconstruct_syntax()
    {
        var entityId = new EntityId(12345);
        var ledgerId = new LedgerId(678);

        var accountId = AccountId.From(entityId, ledgerId);

        var (extractedEntityId, extractedLedgerId) = accountId;

        Assert.Equal(entityId, extractedEntityId);
        Assert.Equal(ledgerId, extractedLedgerId);
    }

    [Fact]
    public void EntityId_max_value_round_trip()
    {
        var original = new EntityId(ulong.MaxValue);

        var serialized = original.ToString();
        var parsed = EntityId.Parse(serialized);

        Assert.Equal(original, parsed);
    }

    [Fact]
    public void AccountId_uniqueness_for_different_entities()
    {
        var ledgerId = new LedgerId(1);

        var accountA = AccountId.From(new EntityId(100), ledgerId);
        var accountB = AccountId.From(new EntityId(200), ledgerId);

        Assert.NotEqual(accountA, accountB);
    }

    [Fact]
    public void AccountId_uniqueness_for_different_ledgers()
    {
        var entityId = new EntityId(42);

        var accountA = AccountId.From(entityId, new LedgerId(1));
        var accountB = AccountId.From(entityId, new LedgerId(2));

        Assert.NotEqual(accountA, accountB);
    }
}