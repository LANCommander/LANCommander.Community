using LANCommander.Server.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace LANCommander.Community.Server.Mcp.Tests;

public sealed class GameToolsTests(McpPluginFixture fixture) : McpTestContext(fixture), IClassFixture<McpPluginFixture>
{
    private readonly Mock<IGameProvider> Games = new(MockBehavior.Strict);

    protected override void RegisterServices(IServiceCollection services) =>
        services.AddScoped(_ => Games.Object);

    [Fact]
    public async Task McpScopedPersonalAccessTokenCanCallTools()
    {
        Games.Setup(x => x.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        Client.DefaultRequestHeaders.Authorization = new("Bearer", "lc_pat_admin_mcp");
        var content = ToolContent(await Call("list_games", new { }));
        Assert.Equal(0, content.GetProperty("total").GetInt32());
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

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateGameRejectsBlankTitles(string title)
    {
        var response = await Call("create_game", new { game = new GameInfo { Title = title } });
        Assert.True(response.GetProperty("result").GetProperty("isError").GetBoolean());
        Games.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SetGameLinksValidatesAllIdsBeforeCallingProvider()
    {
        var response = await Call("set_game_links", new { gameId = Guid.NewGuid(), kind = "Genres", ids = new[] { Guid.NewGuid(), Guid.Empty } });
        Assert.True(response.GetProperty("result").GetProperty("isError").GetBoolean());
        Games.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SetGameLinksPassesNonEmptyIdsToProvider()
    {
        var gameId = Guid.NewGuid();
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid() };
        Games.Setup(x => x.SetLinksAsync(gameId, GameLinkKind.Tags, It.Is<IEnumerable<Guid>>(value => value.SequenceEqual(ids)),
            It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        var response = await Call("set_game_links", new { gameId, kind = "Tags", ids });
        Assert.False(response.GetProperty("result").TryGetProperty("isError", out var error) && error.GetBoolean());
        Games.VerifyAll();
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
