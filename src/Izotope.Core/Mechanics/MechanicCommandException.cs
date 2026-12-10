namespace Izotope.Core.Mechanics;

/// <summary>Команда отклонена правилами механики; API отдаёт текст ошибки как 400.</summary>
public sealed class MechanicCommandException : Exception
{
    public MechanicCommandException(string message)
        : base(message)
    {
    }
}
