using Izotope.Core.Blueprints;
using Izotope.Server.Features.Materials;
using Microsoft.Extensions.Hosting;

namespace Izotope.Server.Services;

/// <summary>
/// Периодически проверяет mtime/размер файлов Data и применяет переопределения
/// (имена веществ, оси, рецепты, характеристики), чтобы игровой процесс видел
/// правки конструктора без перезапуска.
/// </summary>
public sealed class DataHotReloadService : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private readonly SubstanceNameFileStore _names;
    private readonly TraitAxisNameFileStore _axes;
    private readonly RecipeFileStore _recipes;
    private readonly MaterialTraitFileStore _traits;

    public DataHotReloadService(
        SubstanceNameFileStore names,
        TraitAxisNameFileStore axes,
        RecipeFileStore recipes,
        MaterialTraitFileStore traits)
    {
        _names = names;
        _axes = axes;
        _recipes = recipes;
        _traits = traits;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                _names.LoadAndApply();
                _axes.LoadAndApply();
                _recipes.LoadAndApply();
                _traits.LoadAndApply(MaterialTraitRegistry.Default);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning($"Data hot reload: {ex.Message}");
            }

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
