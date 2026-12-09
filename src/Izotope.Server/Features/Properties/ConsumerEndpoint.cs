using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Izotope.Server.Features.Properties;

/// <summary>Подсказка конструктору: какие ключи каналов уже читает код механик.</summary>
public static class ConsumerEndpoint
{
    public static IEndpointRouteBuilder MapConsumerEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/dev/consumers", (PropertyConsumers? consumers) =>
            Results.Ok((consumers?.All ?? [])
                .Select(consumer => new
                {
                    key = consumer.Key,
                    title = consumer.Title,
                    description = consumer.Description,
                })));

        return app;
    }
}
