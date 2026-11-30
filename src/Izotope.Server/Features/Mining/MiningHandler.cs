namespace Izotope.Server.Features.Mining;

/// <summary>
/// Пример фичи добычи для тестирования изоляции фич.
/// </summary>
public interface IMiningHandler
{
    void Execute();
}

public class MiningHandler : IMiningHandler
{
    public void Execute()
    {
        // Mining logic
    }
}