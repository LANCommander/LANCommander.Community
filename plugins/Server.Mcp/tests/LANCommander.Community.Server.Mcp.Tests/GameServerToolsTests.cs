using LANCommander.Server.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace LANCommander.Community.Server.Mcp.Tests;

public sealed class GameServerToolsTests(McpPluginFixture fixture) : McpTestContext(fixture), IClassFixture<McpPluginFixture>
{
    private readonly Mock<IServerProvider> Servers = new(MockBehavior.Strict);

    protected override void RegisterServices(IServiceCollection services) =>
        services.AddScoped(_ => Servers.Object);

    [Fact]
    public async Task ServerListFiltersAndPagesByName()
    {
        Servers.Setup(x => x.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync([
            new() { Name = "Quake server" }, new() { Name = "QUAKE II server" }, new() { Name = "Other" }
        ]);

        var page = ToolContent(await Call("list_servers", new { search = "quake", offset = 1, limit = 1 }));
        Assert.Equal(2, page.GetProperty("total").GetInt32());
        Assert.Equal("QUAKE II server", Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("name").GetString());
        Servers.VerifyAll();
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
}
