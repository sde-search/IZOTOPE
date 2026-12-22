using Izotope.Core.Blueprints;
using Izotope.Core.Simulation;
using Izotope.Server.Features.Admin;
using Izotope.Server.Features.Materials;
using Izotope.Server.DI;
using Izotope.Server.Services;

var root = ServerRoot(args);
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = root,
    WebRootPath = Path.Combine(root, "wwwroot"),
});
// Порт читается из ASPNETCORE_URLS/--urls (например, test-конструктор на 5181),
// с дефолтом http://localhost:5180. Не перезаписываем env принудительно, как было.
var urls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
if (string.IsNullOrWhiteSpace(urls))
    urls = args is { Length: > 0 } a
        ? a.Where(x => x.StartsWith("--urls", StringComparison.OrdinalIgnoreCase))
            .Select(x => x.Split('=', 2).ElementAtOrDefault(1))
            .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s))
        : null;
if (string.IsNullOrWhiteSpace(urls))
    builder.WebHost.UseUrls("http://localhost:5180");
else
    builder.WebHost.UseUrls(urls);

var traitFile = Path.Combine(root, "Data", "material_traits.json");
var traitStore = new MaterialTraitFileStore(traitFile);
traitStore.LoadAndApply(MaterialTraitRegistry.Default);
builder.Services.AddSingleton(traitStore);
builder.Services.AddSingleton(new PropertyFileStore(Path.Combine(root, "Data", "game_properties.json")));
// Issue #114: каталог NPC-цивилизаций (Data/civilizations.json), env IZOTOPE_CIVILIZATIONS приоритетнее.
var civilizationsFile = Environment.GetEnvironmentVariable("IZOTOPE_CIVILIZATIONS");
if (string.IsNullOrWhiteSpace(civilizationsFile))
    civilizationsFile = Path.Combine(root, "Data", "civilizations.json");
builder.Services.AddSingleton(new CivilizationLabFileStore(civilizationsFile));
builder.Services.AddGlyphCodec(builder.Configuration);
builder.Services.AddPropertyMechanics();
builder.Services.AddSingleton(new LabBlueprintFileStore(Path.Combine(root, "Data", "lab_blueprints.json")));

var nameFile = Path.Combine(root, "Data", "substance_names.json");
var nameStore = new SubstanceNameFileStore(nameFile);
nameStore.LoadAndApply();
builder.Services.AddSingleton(nameStore);

var axisNameFile = Path.Combine(root, "Data", "trait_axis_names.json");
var axisNameStore = new TraitAxisNameFileStore(axisNameFile);
axisNameStore.LoadAndApply();
builder.Services.AddSingleton(axisNameStore);

var recipeFile = Path.Combine(root, "Data", "recipe_overrides.json");
var recipeStore = new RecipeFileStore(recipeFile);
recipeStore.LoadAndApply();
builder.Services.AddSingleton(recipeStore);

var app = builder.Build();
// Единая админка только на порту 5180, остальные порты редиректят на неё.
app.UseSingleAdminPage();
app.UseDefaultFiles();
app.UseStaticFiles(StaticFileCachePolicy.Options);
app.MapGet("/", () => Results.Redirect("/constructors.html"));
app.MapDiscoveredEndpoints(EndpointHost.Constructors);
app.MapAdminEndpoints();
app.Run();

static string ServerRoot(string[] args)
{
    // После dotnet publish --self-contained в изолированный каталог src/Izotope.Server тут нет —
    // wwwroot и Data/*.json лежат в выходном каталоге релиза. Явный content root даём env/арг
    // (совпадает с конвенцией ASP.NET --contentRoot), затем пробуем BaseDirectory и его wwwroot.
    var explicitRoot = Environment.GetEnvironmentVariable("CONTENT_ROOT");
    if (string.IsNullOrWhiteSpace(explicitRoot))
    {
        explicitRoot = args is { Length: > 0 } a
            ? a.Where(x => x.StartsWith("--contentRoot", StringComparison.OrdinalIgnoreCase))
                .Select(x => x.Split('=', 2).ElementAtOrDefault(1))
                .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s))
            : null;
    }
    if (!string.IsNullOrWhiteSpace(explicitRoot))
    {
        explicitRoot = Path.GetFullPath(explicitRoot);
        if (Directory.Exists(explicitRoot))
            return explicitRoot;
    }

    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir != null)
    {
        var candidate = Path.Combine(dir.FullName, "src", "Izotope.Server");
        if (Directory.Exists(Path.Combine(candidate, "wwwroot")))
            return candidate;
        if (File.Exists(Path.Combine(dir.FullName, "Izotope.Server.csproj"))
            && Directory.Exists(Path.Combine(dir.FullName, "wwwroot")))
            return dir.FullName;
        dir = dir.Parent;
    }

    throw new InvalidOperationException("Не найден каталог Izotope.Server с wwwroot.");
}
