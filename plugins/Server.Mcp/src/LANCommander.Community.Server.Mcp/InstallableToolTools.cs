using System.ComponentModel;
using LANCommander.Server.Plugins;
using ModelContextProtocol.Server;

namespace LANCommander.Community.Server.Mcp;

[McpServerToolType]
public sealed class InstallableToolTools(IToolProvider tools)
{
    [McpServerTool(Name = "list_tools", ReadOnly = true, Idempotent = true)]
    [Description("Search installable catalog tools by name. These are LANCommander records, not MCP tools.")]
    public async Task<CatalogPage<ToolInfo>> ListTools(string? search = null, int offset = 0, int limit = 25, CancellationToken cancellationToken = default)
    {
        ToolInput.PageBounds(offset, limit);
        return ToolInput.Page(await tools.GetAsync(cancellationToken), x => x.Name, search, offset, limit);
    }

    [McpServerTool(Name = "get_tool", ReadOnly = true, Idempotent = true)]
    [Description("Read every field of an installable catalog tool immediately before updating.")]
    public async Task<ToolInfo> GetTool(Guid id, CancellationToken cancellationToken) =>
        ToolInput.Found(await tools.GetAsync(ToolInput.Id(id), cancellationToken));

    [McpServerTool(Name = "create_tool", Destructive = false)]
    [Description("Create an installable catalog tool. Leave id empty; does not upload an archive.")]
    public Task<ToolInfo> CreateTool(ToolInfo tool, CancellationToken cancellationToken)
    {
        ToolInput.Name(tool.Name);
        return tools.AddAsync(tool with { Id = Guid.Empty }, cancellationToken);
    }

    [McpServerTool(Name = "update_tool", Destructive = true)]
    [Description("Replace ALL writable catalog tool fields. Get the full record first and preserve unrelated fields.")]
    public Task<ToolInfo> UpdateTool(ToolInfo tool, CancellationToken cancellationToken)
    {
        ToolInput.Id(tool.Id);
        ToolInput.Name(tool.Name);
        return tools.UpdateAsync(tool, cancellationToken);
    }

    [McpServerTool(Name = "delete_tool", Destructive = true, Idempotent = true)]
    [Description("Permanently delete a catalog tool and its archive FILES, unlinking it from every game. Obtain explicit user approval before calling.")]
    public Task DeleteTool(Guid id, CancellationToken cancellationToken) =>
        tools.DeleteAsync(ToolInput.Id(id), cancellationToken);
}
