using System.ComponentModel;
using LANCommander.Server.Plugins;
using ModelContextProtocol.Server;

namespace LANCommander.Community.Server.Mcp;

[McpServerToolType]
public sealed class RedistributableTools(IRedistributableProvider redistributables)
{
    [McpServerTool(Name = "list_redistributables", ReadOnly = true, Idempotent = true)]
    [Description("Search catalog redistributables by name, returning a bounded page.")]
    public async Task<CatalogPage<RedistributableInfo>> ListRedistributables(string? search = null, int offset = 0, int limit = 25, CancellationToken cancellationToken = default)
    {
        ToolInput.PageBounds(offset, limit);
        return ToolInput.Page(await redistributables.GetAsync(cancellationToken), x => x.Name, search, offset, limit);
    }

    [McpServerTool(Name = "get_redistributable", ReadOnly = true, Idempotent = true)]
    [Description("Read every redistributable field immediately before updating.")]
    public async Task<RedistributableInfo> GetRedistributable(Guid id, CancellationToken cancellationToken) =>
        ToolInput.Found(await redistributables.GetAsync(ToolInput.Id(id), cancellationToken));

    [McpServerTool(Name = "create_redistributable", Destructive = false)]
    [Description("Create a catalog redistributable. Leave id empty; does not upload an archive.")]
    public Task<RedistributableInfo> CreateRedistributable(RedistributableInfo redistributable, CancellationToken cancellationToken)
    {
        ToolInput.Name(redistributable.Name);
        return redistributables.AddAsync(redistributable with { Id = Guid.Empty }, cancellationToken);
    }

    [McpServerTool(Name = "update_redistributable", Destructive = true)]
    [Description("Replace ALL writable redistributable fields. Get the full record first and preserve unrelated fields.")]
    public Task<RedistributableInfo> UpdateRedistributable(RedistributableInfo redistributable, CancellationToken cancellationToken)
    {
        ToolInput.Id(redistributable.Id);
        ToolInput.Name(redistributable.Name);
        return redistributables.UpdateAsync(redistributable, cancellationToken);
    }

    [McpServerTool(Name = "delete_redistributable", Destructive = true, Idempotent = true)]
    [Description("Permanently delete a redistributable and its archive FILES, unlinking it from every game. Obtain explicit user approval before calling.")]
    public Task DeleteRedistributable(Guid id, CancellationToken cancellationToken) =>
        redistributables.DeleteAsync(ToolInput.Id(id), cancellationToken);
}
