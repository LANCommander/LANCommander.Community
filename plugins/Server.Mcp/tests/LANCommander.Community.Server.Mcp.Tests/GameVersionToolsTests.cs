using LANCommander.Server.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace LANCommander.Community.Server.Mcp.Tests;

public sealed class GameVersionToolsTests(McpPluginFixture fixture) : McpTestContext(fixture), IClassFixture<McpPluginFixture>
{
    private readonly Mock<IGameVersionProvider> Versions = new(MockBehavior.Strict);

    protected override void RegisterServices(IServiceCollection services) =>
        services.AddScoped(_ => Versions.Object);

    [Fact]
    public async Task ListsVersionsForGameInProviderOrderWithPaging()
    {
        var gameId = Guid.NewGuid();
        Versions.Setup(x => x.GetAsync(gameId, It.IsAny<CancellationToken>())).ReturnsAsync([
            new() { Version = "1.0" }, new() { Version = "2.0" }, new() { Version = "3.0" }
        ]);

        var page = ToolContent(await Call("list_game_versions", new { gameId, offset = 1, limit = 1 }));
        Assert.Equal(3, page.GetProperty("total").GetInt32());
        Assert.Equal(1, page.GetProperty("offset").GetInt32());
        Assert.Equal(1, page.GetProperty("limit").GetInt32());
        Assert.Equal("2.0", Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("version").GetString());
        Versions.VerifyAll();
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
}
