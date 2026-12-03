using LANCommander.Server.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace LANCommander.Community.Server.Mcp.Tests;

public sealed class MetadataToolsTests(McpPluginFixture fixture) : McpTestContext(fixture), IClassFixture<McpPluginFixture>
{
    private readonly Mock<IMetadataLookup> Metadata = new(MockBehavior.Strict);

    protected override void RegisterServices(IServiceCollection services)
    {
        services.AddScoped(_ => Metadata.Object);
    }

    [Fact]
    public async Task MetadataProvidersAndGameLookupUseProviderIdentifiers()
    {
        Metadata.Setup(x => x.GetProviderNames()).Returns(["IGDB", "PCGamingWiki"]);
        Metadata.Setup(x => x.GetGameAsync("IGDB", "external-42", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LANCommander.SDK.Models.Manifest.Game { Title = "Quake", Description = "Arena" });

        var providers = ToolContent(await Call("list_metadata_providers", new { }));
        Assert.Equal(["IGDB", "PCGamingWiki"], providers.EnumerateArray().Select(x => x.GetString()));
        var game = ToolContent(await Call("get_metadata", new { providerName = "IGDB", gameId = "external-42" }));
        Assert.Equal("Quake", game.GetProperty("title").GetString());
        Assert.Equal("Arena", game.GetProperty("description").GetString());
        Metadata.VerifyAll();
    }

    [Fact]
    public async Task MissingMetadataIsAnExplicitToolError()
    {
        Metadata.Setup(x => x.GetGameAsync("IGDB", "missing", It.IsAny<CancellationToken>()))
            .ReturnsAsync((LANCommander.SDK.Models.Manifest.Game?)null);

        var response = await Call("get_metadata", new { providerName = "IGDB", gameId = "missing" });
        Assert.True(response.GetProperty("result").GetProperty("isError").GetBoolean());
        Metadata.VerifyAll();
    }

    [Theory]
    [InlineData("", "Quake")]
    [InlineData("IGDB", "  ")]
    public async Task MetadataSearchRejectsBlankInputs(string providerName, string search)
    {
        var response = await Call("search_metadata", new { providerName, search });
        Assert.True(response.GetProperty("result").GetProperty("isError").GetBoolean());
        Metadata.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task MetadataSearchUsesProviderPagingOrder()
    {
        Metadata.Setup(x => x.SearchGamesAsync("IGDB", "Quake", 5, 10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MetadataSearchPage([], false, 5, 10));
        var result = ToolContent(await Call("search_metadata", new { providerName = "IGDB", search = "Quake", offset = 10, limit = 5 }));
        Assert.Equal(5, result.GetProperty("limit").GetInt32());
        Assert.Equal(10, result.GetProperty("offset").GetInt32());
        Metadata.VerifyAll();
    }
}
