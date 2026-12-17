namespace Izotope.Server.Features.Admin;

public sealed record AdminLogsReadResult(
    string Source,
    string Title,
    IReadOnlyList<string> Lines,
    int Count,
    int LinesLimit,
    bool Truncated,
    string? Error);
