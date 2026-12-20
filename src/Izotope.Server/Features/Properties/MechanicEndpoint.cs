using Izotope.Server.DI;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Properties;

/// <summary>Схема механик для конструктора. `/consumers` — устаревший алиас.</summary>
public static class MechanicEndpoint
{
    [EndpointMap(EndpointHost.Both)]
    public static IEndpointRouteBuilder MapMechanicEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/dev/mechanics", (PropertyMechanics? mechanics) =>
            Results.Ok(mechanics?.Describe() ?? []));

        // Оставлено на один релиз для старых клиентов.
        app.MapGet("/api/dev/consumers", (PropertyMechanics? mechanics) =>
            Results.Ok(mechanics?.Describe() ?? []));

        return app;
    }
}
