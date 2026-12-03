using System.Net;
using System.Net.Http.Json;
using LANCommander.Server.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace LANCommander.Community.Server.Mcp.Tests;

public sealed class PersonalAccessTokenTests(McpPluginFixture fixture) : McpTestContext(fixture), IClassFixture<McpPluginFixture>
{
    private readonly Mock<IGameProvider> Games = new(MockBehavior.Strict);

    protected override void RegisterServices(IServiceCollection services) =>
        services.AddScoped(_ => Games.Object);

    [Theory]
    [InlineData("lc_pat_admin_mcp", HttpStatusCode.OK)]
    [InlineData("lc_pat_admin_api", HttpStatusCode.OK)]
    [InlineData("lc_pat_user_mcp", HttpStatusCode.Forbidden)]
    [InlineData("lc_pat_admin_other", HttpStatusCode.Forbidden)]
    [InlineData("lc_pat_revoked", HttpStatusCode.Unauthorized)]
    public async Task TokensFollowHostScopeAndAdministratorRules(string token, HttpStatusCode expected)
    {
        Client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        using var response = await Client.PostAsJsonAsync("/api/Plugins/Mcp", new
        {
            jsonrpc = "2.0",
            id = 1,
            method = "initialize",
            @params = new
            {
                protocolVersion = "2025-03-26",
                capabilities = new { },
                clientInfo = new { name = "integration-test", version = "1.0" }
            }
        });
        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task McpScopedTokenCanCallTools()
    {
        Games.Setup(x => x.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        Client.DefaultRequestHeaders.Authorization = new("Bearer", "lc_pat_admin_mcp");
        var content = ToolContent(await Call("list_games", new { }));
        Assert.Equal(0, content.GetProperty("total").GetInt32());
    }
}
