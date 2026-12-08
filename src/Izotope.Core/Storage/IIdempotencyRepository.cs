namespace Izotope.Core.Storage;

public interface IIdempotencyRepository
{
    Task<bool> TryReserveAsync(string key, CancellationToken ct = default);
    Task CompleteAsync(string key, int statusCode, string responseBody, CancellationToken ct = default);
    Task<(int StatusCode, string ResponseBody)?> GetResultAsync(string key, CancellationToken ct = default);
}