using LANCommander.Server.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace LANCommander.Community.Server.Mcp.Tests;

public sealed class CatalogToolsTests(McpPluginFixture fixture) : McpTestContext(fixture), IClassFixture<McpPluginFixture>
{
    private readonly Mock<IGameProvider> Games = new(MockBehavior.Strict);
    private readonly Mock<IGameVersionProvider> Versions = new(MockBehavior.Strict);
    private readonly Mock<ITaxonomyProvider> Taxonomy = new(MockBehavior.Strict);
    private readonly Mock<IToolProvider> Tools = new(MockBehavior.Strict);
    private readonly Mock<IRedistributableProvider> Redistributables = new(MockBehavior.Strict);
    private readonly Mock<IServerProvider> Servers = new(MockBehavior.Strict);
    private readonly Mock<IMetadataLookup> Metadata = new(MockBehavior.Strict);

    protected override void RegisterServices(IServiceCollection services)
    {
        services.AddScoped(_ => Games.Object);
        services.AddScoped(_ => Versions.Object);
        services.AddScoped(_ => Taxonomy.Object);
        services.AddScoped(_ => Tools.Object);
        services.AddScoped(_ => Redistributables.Object);
        services.AddScoped(_ => Servers.Object);
        services.AddScoped(_ => Metadata.Object);
    }

    [Fact]
    public async Task GameCrudUsesHostProviderAndPreservesFields()
    {
        var id = Guid.NewGuid();
        var game = new GameInfo { Id = id, Title = "Quake", Notes = "Keep these", Published = false };
        Games.Setup(x => x.AddAsync(It.Is<GameInfo>(g => g.Id == Guid.Empty && g.Title == "Quake"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(game);
        Games.Setup(x => x.GetAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(game);
        Games.Setup(x => x.UpdateAsync(It.Is<GameInfo>(g => g.Id == id && g.Title == "Quake II"
            && g.Notes == "Keep these" && !g.Published), It.IsAny<CancellationToken>()))
            .ReturnsAsync(game with { Title = "Quake II" });
        Games.Setup(x => x.DeleteAsync(id, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        Assert.Equal(id, ToolContent(await Call("create_game", new { game })).GetProperty("id").GetGuid());
        Assert.Equal("Keep these", ToolContent(await Call("get_game", new { id })).GetProperty("notes").GetString());
        Assert.Equal("Quake II", ToolContent(await Call("update_game", new { game = game with { Title = "Quake II" } }))
            .GetProperty("title").GetString());
        var deleted = await Call("delete_game", new { id });
        Assert.False(deleted.GetProperty("result").TryGetProperty("isError", out var error) && error.GetBoolean());
        Games.VerifyAll();
    }

    [Fact]
    public async Task GameSearchIsCaseInsensitiveAndPaged()
    {
        Games.Setup(x => x.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync([
            new() { Title = "DOOM" }, new() { Title = "Doom II" }, new() { Title = "Quake" }
        ]);
        var page = ToolContent(await Call("list_games", new { search = "doom", offset = 1, limit = 1 }));
        Assert.Equal(2, page.GetProperty("total").GetInt32());
        Assert.Equal(1, page.GetProperty("offset").GetInt32());
        Assert.Equal("Doom II", page.GetProperty("items")[0].GetProperty("title").GetString());
        Assert.Single(page.GetProperty("items").EnumerateArray());
    }

    [Theory]
    [InlineData(-1, 25)]
    [InlineData(0, 0)]
    [InlineData(0, 101)]
    public async Task InvalidPaginationDoesNotCallProvider(int offset, int limit)
    {
        var response = await Call("list_games", new { offset, limit });
        Assert.True(response.GetProperty("result").GetProperty("isError").GetBoolean());
        Games.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task MissingRecordIsAnExplicitToolError()
    {
        Games.Setup(x => x.GetAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((GameInfo?)null);
        var response = await Call("get_game", new { id = Guid.NewGuid() });
        Assert.True(response.GetProperty("result").GetProperty("isError").GetBoolean());
    }

    [Fact]
    public async Task EmptyDeleteIdDoesNotCallProvider()
    {
        var response = await Call("delete_game", new { id = Guid.Empty });
        Assert.True(response.GetProperty("result").GetProperty("isError").GetBoolean());
        Games.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ProviderFailureIsNotReportedAsSuccess()
    {
        Games.Setup(x => x.GetAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("Database unavailable"));
        var response = await Call("list_games", new { });
        Assert.True(response.GetProperty("result").GetProperty("isError").GetBoolean());
    }

    [Fact]
    public async Task TaxonomyCrudUsesCorrectKind()
    {
        var id = Guid.NewGuid();
        Taxonomy.Setup(x => x.AddAsync(TaxonomyKind.Genre, "FPS", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TaxonomyInfo { Id = id, Kind = TaxonomyKind.Genre, Name = "FPS" });
        Taxonomy.Setup(x => x.RenameAsync(TaxonomyKind.Genre, id, "Shooter", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TaxonomyInfo { Id = id, Kind = TaxonomyKind.Genre, Name = "Shooter" });
        Taxonomy.Setup(x => x.DeleteAsync(TaxonomyKind.Genre, id, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        Assert.Equal("FPS", ToolContent(await Call("create_taxonomy", new { kind = "Genre", name = "FPS" }))
            .GetProperty("name").GetString());
        Assert.Equal("Shooter", ToolContent(await Call("rename_taxonomy", new { kind = "Genre", id, name = "Shooter" }))
            .GetProperty("name").GetString());
        await Call("delete_taxonomy", new { kind = "Genre", id });
        Taxonomy.VerifyAll();
    }

    [Fact]
    public async Task GameVersionCrudUsesHostProvider()
    {
        var gameId = Guid.NewGuid();
        var id = Guid.NewGuid();
        var version = new GameVersionInfo { Id = id, GameId = gameId, Version = "1.0", Changelog = "Keep" };
        Versions.Setup(x => x.CreateAsync(gameId, "1.0", "Keep", It.IsAny<CancellationToken>())).ReturnsAsync(version);
        Versions.Setup(x => x.GetVersionAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(version);
        Versions.Setup(x => x.UpdateAsync(It.Is<GameVersionInfo>(v => v.Id == id && v.Changelog == "Keep" && v.Version == "2.0"),
            It.IsAny<CancellationToken>())).ReturnsAsync(version with { Version = "2.0" });
        Versions.Setup(x => x.DeleteAsync(id, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        Assert.Equal(id, ToolContent(await Call("create_game_version", new { gameId, version = "1.0", changelog = "Keep" }))
            .GetProperty("id").GetGuid());
        Assert.Equal("1.0", ToolContent(await Call("get_game_version", new { id })).GetProperty("version").GetString());
        Assert.Equal("2.0", ToolContent(await Call("update_game_version", new { version = version with { Version = "2.0" } }))
            .GetProperty("version").GetString());
        await Call("delete_game_version", new { id });
        Versions.VerifyAll();
    }

    [Fact]
    public async Task CatalogToolCrudUsesHostProvider()
    {
        var id = Guid.NewGuid();
        var tool = new ToolInfo { Id = id, Name = "Mod manager", Notes = "Keep", AlwaysInstall = true };
        Tools.Setup(x => x.AddAsync(It.Is<ToolInfo>(v => v.Id == Guid.Empty && v.Name == tool.Name), It.IsAny<CancellationToken>()))
            .ReturnsAsync(tool);
        Tools.Setup(x => x.GetAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(tool);
        Tools.Setup(x => x.UpdateAsync(It.Is<ToolInfo>(v => v.Id == id && v.Notes == "Keep" && v.AlwaysInstall), It.IsAny<CancellationToken>()))
            .ReturnsAsync(tool with { Name = "Updated" });
        Tools.Setup(x => x.DeleteAsync(id, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        Assert.Equal(id, ToolContent(await Call("create_tool", new { tool })).GetProperty("id").GetGuid());
        Assert.Equal(tool.Name, ToolContent(await Call("get_tool", new { id })).GetProperty("name").GetString());
        Assert.Equal("Updated", ToolContent(await Call("update_tool", new { tool = tool with { Name = "Updated" } }))
            .GetProperty("name").GetString());
        await Call("delete_tool", new { id });
        Tools.VerifyAll();
    }

    [Fact]
    public async Task RedistributableCrudUsesHostProvider()
    {
        var id = Guid.NewGuid();
        var redistributable = new RedistributableInfo { Id = id, Name = "Runtime", OptionSchema = "{\"keep\":true}" };
        Redistributables.Setup(x => x.AddAsync(It.Is<RedistributableInfo>(v => v.Id == Guid.Empty && v.Name == "Runtime"),
            It.IsAny<CancellationToken>())).ReturnsAsync(redistributable);
        Redistributables.Setup(x => x.GetAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(redistributable);
        Redistributables.Setup(x => x.UpdateAsync(It.Is<RedistributableInfo>(v => v.Id == id && v.OptionSchema == redistributable.OptionSchema),
            It.IsAny<CancellationToken>())).ReturnsAsync(redistributable with { Name = "Updated" });
        Redistributables.Setup(x => x.DeleteAsync(id, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        Assert.Equal(id, ToolContent(await Call("create_redistributable", new { redistributable })).GetProperty("id").GetGuid());
        Assert.Equal("Runtime", ToolContent(await Call("get_redistributable", new { id })).GetProperty("name").GetString());
        Assert.Equal("Updated", ToolContent(await Call("update_redistributable", new { redistributable = redistributable with { Name = "Updated" } }))
            .GetProperty("name").GetString());
        await Call("delete_redistributable", new { id });
        Redistributables.VerifyAll();
    }

    [Fact]
    public async Task ServerCrudUsesHostProvider()
    {
        var id = Guid.NewGuid();
        var server = new ServerInfo { Id = id, Name = "Quake server", Path = "quake", Port = 26000, Autostart = false };
        Servers.Setup(x => x.AddAsync(It.Is<ServerInfo>(v => v.Id == Guid.Empty && v.Name == server.Name), It.IsAny<CancellationToken>()))
            .ReturnsAsync(server);
        Servers.Setup(x => x.GetAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(server);
        Servers.Setup(x => x.UpdateAsync(It.Is<ServerInfo>(v => v.Id == id && v.Path == "quake" && v.Port == 26000 && !v.Autostart),
            It.IsAny<CancellationToken>())).ReturnsAsync(server with { Name = "Updated" });
        Servers.Setup(x => x.DeleteAsync(id, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        Assert.Equal(id, ToolContent(await Call("create_server", new { server })).GetProperty("id").GetGuid());
        Assert.Equal("quake", ToolContent(await Call("get_server", new { id })).GetProperty("path").GetString());
        Assert.Equal("Updated", ToolContent(await Call("update_server", new { server = server with { Name = "Updated" } }))
            .GetProperty("name").GetString());
        await Call("delete_server", new { id });
        Servers.VerifyAll();
    }

    [Fact]
    public async Task LinksAreReplacedUsingCorrectKind()
    {
        var gameId = Guid.NewGuid();
        var genreId = Guid.NewGuid();
        Games.Setup(x => x.GetLinksAsync(gameId, GameLinkKind.Genres, It.IsAny<CancellationToken>())).ReturnsAsync([genreId]);
        Games.Setup(x => x.SetLinksAsync(gameId, GameLinkKind.Genres, It.Is<IEnumerable<Guid>>(ids => !ids.Any()),
            It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        Assert.Equal(genreId, ToolContent(await Call("get_game_links", new { gameId, kind = "Genres" }))[0].GetGuid());
        await Call("set_game_links", new { gameId, kind = "Genres", ids = Array.Empty<Guid>() });
        Games.VerifyAll();
    }
}
