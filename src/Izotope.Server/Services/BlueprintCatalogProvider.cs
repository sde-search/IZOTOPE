using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Infrastructure.Blueprints;
using Izotope.Infrastructure.Postgres;

namespace Izotope.Server.Services;

/// <summary>Снимок чертежей из файла конструкторов и PostgreSQL для механик.</summary>
public sealed class BlueprintCatalogView : IBlueprintView
{
    private readonly IReadOnlyDictionary<string, BlueprintInfo> _byId;

    public BlueprintCatalogView(IReadOnlyDictionary<string, BlueprintInfo> byId)
    {
        _byId = byId;
    }

    public BlueprintInfo? GetBlueprint(string blueprintId) =>
        _byId.GetValueOrDefault(blueprintId);
}

/// <summary>Собирает чертежи на момент команды или тика: файл конструкторов, затем БД.</summary>
public sealed class BlueprintCatalogProvider
{
    private readonly LabBlueprintFileStore? _file;
    private readonly CustomBlueprintRepository? _repository;

    public BlueprintCatalogProvider(
        LabBlueprintFileStore? file = null,
        CustomBlueprintRepository? repository = null)
    {
        _file = file;
        _repository = repository;
    }

    public async Task<IBlueprintView> LoadAsync(CancellationToken ct = default)
    {
        var map = new Dictionary<string, BlueprintInfo>(StringComparer.Ordinal);
        foreach (var info in await LoadInfosAsync(ct))
            map[info.Id] = info;
        return new BlueprintCatalogView(map);
    }

    /// <summary>Полный список чертежей: файл конструкторов, затем PostgreSQL.</summary>
    public async Task<IReadOnlyList<BlueprintInfo>> LoadInfosAsync(CancellationToken ct = default)
    {
        var map = new Dictionary<string, BlueprintInfo>(StringComparer.Ordinal);
        if (_file != null)
        {
            foreach (var row in _file.List())
                Add(map, row);
        }

        if (_repository != null)
        {
            foreach (var row in await _repository.ListAsync(ct))
                Add(map, row);
        }

        return map.Values.ToList();
    }

    private static void Add(Dictionary<string, BlueprintInfo> map, StoredCustomBlueprint row)
    {
        var graph = CustomBlueprintJson.Deserialize(row.DisplayName, row.GraphJson);
        if (graph == null)
            return;

        map[row.BlueprintId] = new BlueprintInfo
        {
            Id = row.BlueprintId,
            Name = row.DisplayName,
            Category = row.Category,
            Cells = graph.Nodes
                .Select(node => (
                    Node: node,
                    Mass: node.Mass > UInt128.Zero ? node.Mass : node.RandomMass?.Min ?? UInt128.Zero))
                .Where(entry => entry.Mass > UInt128.Zero)
                .Select(entry => new BlueprintCellRef(
                    entry.Node.Id,
                    new LedgerId(entry.Node.LedgerId),
                    entry.Mass))
                .ToList(),
            Properties = graph.Properties
                .Select(use => use.PropertyId)
                .Distinct(StringComparer.Ordinal)
                .ToList(),
            Nodes = graph.Nodes.ToList(),
        };
    }
}
