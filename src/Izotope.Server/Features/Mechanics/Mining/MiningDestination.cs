namespace Izotope.Server.Features.Mechanics.Mining;

/// <summary>Куда идёт добыча: свой трюм с лимитом или счёт корабля владельца без лимита.</summary>
internal sealed record MiningDestination(
    string Kind,
    long? EntityId,
    bool Limited,
    UInt128 Capacity,
    UInt128 Used,
    UInt128 Free)
{
    public const string OwnCargo = "own_cargo";
    public const string OwnerShipAccount = "owner_ship_account";
    public const string NoneKind = "none";

    public static MiningDestination None { get; } =
        new(NoneKind, null, false, UInt128.Zero, UInt128.Zero, UInt128.Zero);
}
