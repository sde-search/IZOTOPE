using Izotope.Infrastructure.Glyphs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Izotope.Server.Services;

/// <summary>
/// Единая регистрация <see cref="GlyphCodec"/> для игрового сервера и конструктора:
/// <c>Glyphs:Secret</c> из конфигурации, затем env <c>IZOTOPE_GLYPH_SECRET</c>, затем dev-fallback.
/// </summary>
public static class GlyphCodecRegistration
{
    public const string DefaultSecret = "izotope-dev-glyph-secret";
    public const string EnvName = "IZOTOPE_GLYPH_SECRET";

    public static string ResolveSecret(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return configuration["Glyphs:Secret"]
            ?? Environment.GetEnvironmentVariable(EnvName)
            ?? DefaultSecret;
    }

    public static IServiceCollection AddGlyphCodec(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton(new GlyphCodec(ResolveSecret(configuration)));
        return services;
    }
}
