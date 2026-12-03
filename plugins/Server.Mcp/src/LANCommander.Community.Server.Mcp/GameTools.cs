using System.ComponentModel;
using LANCommander.Server.Plugins;
using ModelContextProtocol.Server;

namespace LANCommander.Community.Server.Mcp;

[McpServerToolType]
public sealed class GameTools(IGameProvider games)
{
    [McpServerTool(Name = "list_games", ReadOnly = true, Idempotent = true)]
    [Description("Search games and add-ons by title, including unpublished records. Returns a bounded page and total match count.")]
    public async Task<CatalogPage<GameInfo>> ListGames(string? search = null, int offset = 0, int limit = 25, CancellationToken cancellationToken = default)
    {
        ToolInput.PageBounds(offset, limit);
        return ToolInput.Page(await games.GetAsync(cancellationToken), x => x.Title, search, offset, limit);
    }

    [McpServerTool(Name = "get_game", ReadOnly = true, Idempotent = true)]
    [Description("Read every field of a game or add-on. Read immediately before updating.")]
    public async Task<GameInfo> GetGame(Guid id, CancellationToken cancellationToken) =>
        ToolInput.Found(await games.GetAsync(ToolInput.Id(id), cancellationToken));

    [McpServerTool(Name = "create_game", Destructive = false)]
    [Description("Create a game or add-on. Leave id empty; specify title and other desired fields. Does not upload an archive.")]
    public Task<GameInfo> CreateGame(GameInfo game, CancellationToken cancellationToken)
    {
        ToolInput.Name(game.Title);
        return games.AddAsync(game with { Id = Guid.Empty }, cancellationToken);
    }

    [McpServerTool(Name = "update_game", Destructive = true)]
    [Description("Replace ALL writable game fields. First get_game, then change only intended fields and submit the full record; omitted fields reset to defaults.")]
    public Task<GameInfo> UpdateGame(GameInfo game, CancellationToken cancellationToken)
    {
        ToolInput.Id(game.Id);
        ToolInput.Name(game.Title);
        return games.UpdateAsync(game, cancellationToken);
    }

    [McpServerTool(Name = "delete_game", Destructive = true, Idempotent = true)]
    [Description("Permanently delete a game, its archives and media, INCLUDING FILES. Obtain explicit user approval before calling.")]
    public Task DeleteGame(Guid id, CancellationToken cancellationToken) =>
        games.DeleteAsync(ToolInput.Id(id), cancellationToken);

    [McpServerTool(Name = "get_game_links", ReadOnly = true, Idempotent = true)]
    [Description("Read ids linked to a game for one kind: categories, collections, developers, genres, platforms, publishers, tags, redistributables, or tools.")]
    public Task<IReadOnlyList<Guid>> GetGameLinks(Guid gameId, GameLinkKind kind, CancellationToken cancellationToken) =>
        games.GetLinksAsync(ToolInput.Id(gameId), kind, cancellationToken);

    [McpServerTool(Name = "set_game_links", Destructive = true, Idempotent = true)]
    [Description("Replace ALL game links of the chosen kind. Read existing links first; an empty ids array unlinks everything of that kind.")]
    public Task SetGameLinks(Guid gameId, GameLinkKind kind, Guid[] ids, CancellationToken cancellationToken)
    {
        foreach (var id in ids)
            ToolInput.Id(id);
        return games.SetLinksAsync(ToolInput.Id(gameId), kind, ids, cancellationToken);
    }
}
