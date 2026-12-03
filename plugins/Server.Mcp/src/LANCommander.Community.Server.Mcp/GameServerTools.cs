using System.ComponentModel;
using LANCommander.Server.Plugins;
using ModelContextProtocol.Server;

namespace LANCommander.Community.Server.Mcp;

[McpServerToolType]
public sealed class GameServerTools(IServerProvider servers)
{
    [McpServerTool(Name = "list_servers", ReadOnly = true, Idempotent = true)]
    [Description("Search dedicated game server configuration by name. Does not start or stop servers or expose console passwords.")]
    public async Task<CatalogPage<ServerInfo>> ListServers(string? search = null, int offset = 0, int limit = 25, CancellationToken cancellationToken = default)
    {
        ToolInput.PageBounds(offset, limit);
        return ToolInput.Page(await servers.GetAsync(cancellationToken), x => x.Name, search, offset, limit);
    }

    [McpServerTool(Name = "get_server", ReadOnly = true, Idempotent = true)]
    [Description("Read every game server configuration field immediately before updating. Does not expose console passwords.")]
    public async Task<ServerInfo> GetServer(Guid id, CancellationToken cancellationToken) =>
        ToolInput.Found(await servers.GetAsync(ToolInput.Id(id), cancellationToken));

    [McpServerTool(Name = "create_server", Destructive = true)]
    [Description("Create game server configuration, including executable, arguments and autostart settings. Leave id empty. Obtain approval for executable/script paths and autostart.")]
    public Task<ServerInfo> CreateServer(ServerInfo server, CancellationToken cancellationToken)
    {
        ToolInput.Name(server.Name);
        return servers.AddAsync(server with { Id = Guid.Empty }, cancellationToken);
    }

    [McpServerTool(Name = "update_server", Destructive = true)]
    [Description("Replace ALL writable game server configuration fields, including executable/script paths and autostart. Get the full record first; obtain approval for operational changes.")]
    public Task<ServerInfo> UpdateServer(ServerInfo server, CancellationToken cancellationToken)
    {
        ToolInput.Id(server.Id);
        ToolInput.Name(server.Name);
        return servers.UpdateAsync(server, cancellationToken);
    }

    [McpServerTool(Name = "delete_server", Destructive = true, Idempotent = true)]
    [Description("Delete game server configuration. Obtain explicit user approval before calling.")]
    public Task DeleteServer(Guid id, CancellationToken cancellationToken) =>
        servers.DeleteAsync(ToolInput.Id(id), cancellationToken);
}
