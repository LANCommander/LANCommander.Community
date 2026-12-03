using LANCommander.Server.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace LANCommander.Community.Server.Mcp.Tests;

public sealed class InstallableToolToolsTests(McpPluginFixture fixture) : McpTestContext(fixture), IClassFixture<McpPluginFixture>
{
    private readonly Mock<IToolProvider> Tools = new(MockBehavior.Strict);

    protected override void RegisterServices(IServiceCollection services) =>
        services.AddScoped(_ => Tools.Object);

    [Fact]
    public async Task CatalogToolListFiltersAndPagesByName()
    {
        Tools.Setup(x => x.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync([
            new() { Name = "Mod manager" }, new() { Name = "MOD editor" }, new() { Name = "Launcher" }
        ]);

        var page = ToolContent(await Call("list_tools", new { search = "mod", offset = 1, limit = 1 }));
        Assert.Equal(2, page.GetProperty("total").GetInt32());
        Assert.Equal("MOD editor", Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("name").GetString());
        Tools.VerifyAll();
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
}
