using LANCommander.Server.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace LANCommander.Community.Server.Mcp.Tests;

public sealed class TaxonomyToolsTests(McpPluginFixture fixture) : McpTestContext(fixture), IClassFixture<McpPluginFixture>
{
    private readonly Mock<ITaxonomyProvider> Taxonomy = new(MockBehavior.Strict);

    protected override void RegisterServices(IServiceCollection services) =>
        services.AddScoped(_ => Taxonomy.Object);

    [Fact]
    public async Task TaxonomyListAndGetUseKindAndReturnMatchingRecords()
    {
        var id = Guid.NewGuid();
        var genre = new TaxonomyInfo { Id = id, Kind = TaxonomyKind.Genre, Name = "Shooter" };
        Taxonomy.Setup(x => x.GetAsync(TaxonomyKind.Genre, It.IsAny<CancellationToken>())).ReturnsAsync([
            genre, new() { Kind = TaxonomyKind.Genre, Name = "Shooter II" }, new() { Kind = TaxonomyKind.Genre, Name = "Racing" }
        ]);
        Taxonomy.Setup(x => x.GetAsync(TaxonomyKind.Genre, id, It.IsAny<CancellationToken>())).ReturnsAsync(genre);

        var page = ToolContent(await Call("list_taxonomy", new { kind = "Genre", search = "SHOOTER", offset = 1, limit = 1 }));
        Assert.Equal(2, page.GetProperty("total").GetInt32());
        Assert.Equal("Shooter II", Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("name").GetString());
        Assert.Equal("Shooter", ToolContent(await Call("get_taxonomy", new { kind = "Genre", id })).GetProperty("name").GetString());
        Taxonomy.VerifyAll();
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
}
