namespace Izotope.Server.Features.Admin;

/// <summary>
/// Описание источника логов для страницы /logs.html. Список источников
/// задан жёстко в AdminLogsService; из запроса принимается только id.
/// </summary>
public sealed record AdminLogSource(
    string Id,
    string Title,
    string Kind,
    string Env,
    string? Unit,
    bool Exists);
