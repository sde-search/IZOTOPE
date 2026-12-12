using Izotope.Core.Blueprints;
using Izotope.Core.Simulation;
using Izotope.Server.Features.Blueprints;
using Izotope.Server.Features.Materials;
using Izotope.Server.DI;
using Izotope.Server.Features.Properties;
using Izotope.Server.Services;

var root = ServerRoot();
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = root,
    WebRootPath = Path.Combine(root, "wwwroot"),
});
builder.WebHost.UseUrls("http://localhost:5180");

var traitFile = Path.Combine(root, "Data", "material_traits.json");
var traitStore = new MaterialTraitFileStore(traitFile);
traitStore.LoadAndApply(MaterialTraitRegistry.Default);
builder.Services.AddSingleton(traitStore);
builder.Services.AddSingleton(new PropertyFileStore(Path.Combine(root, "Data", "game_properties.json")));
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
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/", () => Results.Redirect("/constructors.html"));
app.MapMaterialTraitEndpoints();
app.MapMaterialNameEndpoints();
app.MapTraitAxisEndpoints();
app.MapRecipeEndpoints();
app.MapPropertyEndpoints();
app.MapMechanicEndpoints();
app.MapCustomBlueprintEndpoints();
app.Run();

static string ServerRoot()
{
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
