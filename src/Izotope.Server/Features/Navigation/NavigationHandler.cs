namespace Izotope.Server.Features.Navigation;

/// <summary>
/// Пример фичи навигации для тестирования изоляции фич.
/// </summary>
public interface INavigationHandler
{
    void Execute();
}

public class NavigationHandler : INavigationHandler
{
    public void Execute()
    {
        // Navigation logic
    }
}