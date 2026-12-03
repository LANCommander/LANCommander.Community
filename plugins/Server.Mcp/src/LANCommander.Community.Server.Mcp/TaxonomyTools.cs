using System.ComponentModel;
using LANCommander.Server.Plugins;
using ModelContextProtocol.Server;

namespace LANCommander.Community.Server.Mcp;

[McpServerToolType]
public sealed class TaxonomyTools(ITaxonomyProvider taxonomy)
{
    [McpServerTool(Name = "list_taxonomy", ReadOnly = true, Idempotent = true)]
    [Description("Search taxonomy by name for a kind: Category, Collection, Company, Engine, Genre, Platform or Tag.")]
    public async Task<CatalogPage<TaxonomyInfo>> ListTaxonomy(TaxonomyKind kind, string? search = null, int offset = 0, int limit = 25, CancellationToken cancellationToken = default)
    {
        ToolInput.PageBounds(offset, limit);
        return ToolInput.Page(await taxonomy.GetAsync(kind, cancellationToken), x => x.Name, search, offset, limit);
    }

    [McpServerTool(Name = "get_taxonomy", ReadOnly = true, Idempotent = true)]
    [Description("Read a taxonomy record by kind and id.")]
    public async Task<TaxonomyInfo> GetTaxonomy(TaxonomyKind kind, Guid id, CancellationToken cancellationToken) =>
        ToolInput.Found(await taxonomy.GetAsync(kind, ToolInput.Id(id), cancellationToken));

    [McpServerTool(Name = "create_taxonomy", Destructive = false)]
    [Description("Create a named taxonomy record of a kind. Duplicate names are allowed; search first to avoid duplicates.")]
    public Task<TaxonomyInfo> CreateTaxonomy(TaxonomyKind kind, string name, CancellationToken cancellationToken) =>
        taxonomy.AddAsync(kind, ToolInput.Name(name), cancellationToken);

    [McpServerTool(Name = "rename_taxonomy", Destructive = true, Idempotent = true)]
    [Description("Rename a taxonomy record without changing its id or game links.")]
    public Task<TaxonomyInfo> RenameTaxonomy(TaxonomyKind kind, Guid id, string name, CancellationToken cancellationToken) =>
        taxonomy.RenameAsync(kind, ToolInput.Id(id), ToolInput.Name(name), cancellationToken);

    [McpServerTool(Name = "delete_taxonomy", Destructive = true, Idempotent = true)]
    [Description("Delete a taxonomy record and unlink it from EVERY game. Obtain explicit user approval before calling.")]
    public Task DeleteTaxonomy(TaxonomyKind kind, Guid id, CancellationToken cancellationToken) =>
        taxonomy.DeleteAsync(kind, ToolInput.Id(id), cancellationToken);
}
