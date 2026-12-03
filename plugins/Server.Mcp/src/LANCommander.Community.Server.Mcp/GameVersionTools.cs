using System.ComponentModel;
using LANCommander.Server.Plugins;
using ModelContextProtocol.Server;

namespace LANCommander.Community.Server.Mcp;

[McpServerToolType]
public sealed class GameVersionTools(IGameVersionProvider versions)
{
    [McpServerTool(Name = "list_game_versions", ReadOnly = true, Idempotent = true)]
    [Description("Read a game's versions, oldest first, in bounded pages.")]
    public async Task<CatalogPage<GameVersionInfo>> ListGameVersions(Guid gameId, int offset = 0, int limit = 25, CancellationToken cancellationToken = default)
    {
        ToolInput.PageBounds(offset, limit);
        return ToolInput.Page(await versions.GetAsync(ToolInput.Id(gameId), cancellationToken), x => x.Version, null, offset, limit);
    }

    [McpServerTool(Name = "get_game_version", ReadOnly = true, Idempotent = true)]
    [Description("Read every field of a game version immediately before updating it.")]
    public async Task<GameVersionInfo> GetGameVersion(Guid id, CancellationToken cancellationToken) =>
        ToolInput.Found(await versions.GetVersionAsync(ToolInput.Id(id), cancellationToken));

    [McpServerTool(Name = "create_game_version", Destructive = true)]
    [Description("Create a version after the latest, carrying over its actions, scripts, save paths, options and redistributables. Also PUBLISHES an existing latest draft.")]
    public Task<GameVersionInfo> CreateGameVersion(Guid gameId, string version, string? changelog = null, CancellationToken cancellationToken = default) =>
        versions.CreateAsync(ToolInput.Id(gameId), ToolInput.Name(version), changelog, cancellationToken);

    [McpServerTool(Name = "update_game_version", Destructive = true)]
    [Description("Replace ALL writable version fields: number, changelog, sort order, published state and option schema. Get the version first and preserve unrelated fields.")]
    public Task<GameVersionInfo> UpdateGameVersion(GameVersionInfo version, CancellationToken cancellationToken)
    {
        ToolInput.Id(version.Id);
        ToolInput.Name(version.Version);
        return versions.UpdateAsync(version, cancellationToken);
    }

    [McpServerTool(Name = "delete_game_version", Destructive = true, Idempotent = true)]
    [Description("Permanently delete a version, its archive FILE, actions, scripts and save paths. Obtain explicit user approval before calling.")]
    public Task DeleteGameVersion(Guid id, CancellationToken cancellationToken) =>
        versions.DeleteAsync(ToolInput.Id(id), cancellationToken);
}
