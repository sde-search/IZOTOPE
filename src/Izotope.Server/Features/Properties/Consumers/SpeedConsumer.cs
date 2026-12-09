using Izotope.Core.Blueprints;

namespace Izotope.Server.Features.Properties.Consumers;

/// <summary>
/// Первый потребитель канала: скорость. Оценка живёт здесь, а не в свойстве.
/// </summary>
public sealed class SpeedConsumer : IPropertyConsumer
{
    public const long BaseSpeed = 42;
    public const long MaxSpeed = 420;

    public string Key => "speed";
    public string Title => "движение";
    public string Description => "Скорость объекта, ед/ч";

    /// <summary>42 × КПД / 1000, кламп 1..420; ноль — канала нет.</summary>
    public static long Value(int efficiencyPermille)
    {
        if (efficiencyPermille <= 0)
            return 0;

        var value = BaseSpeed * efficiencyPermille / 1000;
        return Math.Clamp(value, 1, MaxSpeed);
    }

    public long? Evaluate(PropertyChannel channel) => Value(channel.EfficiencyPermille);
}
