using LANCommander.Server.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace LANCommander.Community.Server.Mcp.Tests;

public sealed class RedistributableToolsTests(McpPluginFixture fixture) : McpTestContext(fixture), IClassFixture<McpPluginFixture>
{
    private readonly Mock<IRedistributableProvider> Redistributables = new(MockBehavior.Strict);

    protected override void RegisterServices(IServiceCollection services) =>
        services.AddScoped(_ => Redistributables.Object);

    [Fact]
    public async Task RedistributableListFiltersAndPagesByName()
    {
        Redistributables.Setup(x => x.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync([
            new() { Name = "Runtime 1" }, new() { Name = "RUNTIME 2" }, new() { Name = "Other" }
        ]);

        var page = ToolContent(await Call("list_redistributables", new { search = "runtime", offset = 1, limit = 1 }));
        Assert.Equal(2, page.GetProperty("total").GetInt32());
        Assert.Equal("RUNTIME 2", Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("name").GetString());
        Redistributables.VerifyAll();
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
}
