using Izotope.Core.Mechanics;

namespace Izotope.Core.Blueprints;

/// <summary>
/// Вход механики: кормящие ячейки, общая масса объекта, свойства канала,
/// параметры автора и характеристики веществ.
/// </summary>
public sealed class MechanicContext
{
    public required IReadOnlyList<MaterialFill> Cells { get; init; }
    public required UInt128 TotalMass { get; init; }
    public required IReadOnlyList<GameProperty> Properties { get; init; }
    public IReadOnlyDictionary<string, string> Parameters { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);
    public required MaterialTraitRegistry Traits { get; init; }

    /// <summary>Сводка канала (полезная масса, масса ячеек, КПД).</summary>
    public PropertyChannel Channel { get; init; } = PropertyChannel.Empty;

    /// <summary>JSON состояния механики (для чистого превью и миграций).</summary>
    public string StateJson { get; init; } = "{}";

    /// <summary>Источник случайных значений; по умолчанию штатный.</summary>
    public IRandomizer Randomizer { get; init; } = Izotope.Core.Mechanics.Randomizer.Default;

    /// <summary>Seed сущности/превью для случайных параметров.</summary>
    public ulong Seed { get; init; }

    /// <summary>Масса груза. Калькулятор корабля подставляет трюм; у превью чертежа груза нет.</summary>
    public UInt128 CargoMass { get; init; }
}
