using System.Collections.Concurrent;

namespace Izotope.Server.Services;

/// <summary>Память идемпотентных ответов точечного курса на время процесса.</summary>
public sealed class NavigationIdempotencyMemory
{
    private readonly ConcurrentDictionary<string, (int Status, string Body)> _seen = new();

    public bool TryGet(string key, out int status, out string body)
    {
        if (_seen.TryGetValue(key, out var hit))
        {
            status = hit.Status;
            body = hit.Body;
            return true;
        }

        status = 0;
        body = "";
        return false;
    }

    public void Remember(string key, int status, string body) =>
        _seen.TryAdd(key, (status, body));
}
