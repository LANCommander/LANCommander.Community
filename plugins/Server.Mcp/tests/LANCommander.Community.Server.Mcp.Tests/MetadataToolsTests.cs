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
