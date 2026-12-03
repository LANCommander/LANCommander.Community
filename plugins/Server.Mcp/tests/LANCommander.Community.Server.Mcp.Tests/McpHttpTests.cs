using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using LANCommander.SDK.Plugins;
using LANCommander.Community.Server.Mcp.Pages;
using LANCommander.Server.Plugins;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace LANCommander.Community.Server.Mcp.Tests;

public sealed class McpHttpTests(McpPluginFixture fixture) : McpTestContext(fixture), IClassFixture<McpPluginFixture>
{
    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("user", HttpStatusCode.Forbidden)]
    public async Task EveryRequestRequiresAdministrator(string? token, HttpStatusCode expected)
    {
        Client.DefaultRequestHeaders.Authorization = token is null ? null : new("Bearer", token);
        foreach (var method in new[] { "initialize", "tools/list", "tools/call" })
        {
            using var response = await Client.PostAsJsonAsync("/api/Plugins/Mcp",
                new { jsonrpc = "2.0", id = 1, method });
            Assert.Equal(expected, response.StatusCode);
        }
        using var get = await Client.GetAsync("/api/Plugins/Mcp");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, get.StatusCode);
    }

    [Fact]
    public async Task DiscoveryExposesExpectedToolsAndSafetyAnnotations()
    {
        var response = await Request("tools/list");
        var tools = response.GetProperty("result").GetProperty("tools").EnumerateArray().ToArray();
        Assert.Equal(35, tools.Length);
        Assert.Equal(tools.Length, tools.Select(x => x.GetProperty("name").GetString()).Distinct().Count());
        var read = tools.Single(x => x.GetProperty("name").GetString() == "list_games");
        Assert.True(read.GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
        var delete = tools.Single(x => x.GetProperty("name").GetString() == "delete_game");
        Assert.True(delete.GetProperty("annotations").GetProperty("destructiveHint").GetBoolean());
        Assert.DoesNotContain(tools, x => x.GetProperty("name").GetString()!.Contains("script"));
        var create = tools.Single(x => x.GetProperty("name").GetString() == "create_game");
        Assert.Contains("game", create.GetProperty("inputSchema").GetProperty("properties").ToString());
    }

    [Theory]
    [InlineData("https://untrusted.example")]
    [InlineData("null")]
    [InlineData("http://localhost:9000")]
    [InlineData("http://localhost/invalid-path")]
    [InlineData("http://user@localhost")]
    [InlineData("http://localhost, https://untrusted.example")]
    public async Task CrossOriginBrowserRequestIsRejected(string origin)
    {
        Client.DefaultRequestHeaders.Add("Origin", origin);
        using var response = await Client.PostAsJsonAsync("/api/Plugins/Mcp",
            new { jsonrpc = "2.0", id = 1, method = "tools/list" });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task SameOriginBrowserRequestIsAllowed()
    {
        Client.DefaultRequestHeaders.Add("Origin", "http://localhost");
        var response = await Request("tools/list");
        Assert.Equal(35, response.GetProperty("result").GetProperty("tools").GetArrayLength());
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("user", HttpStatusCode.Forbidden)]
    [InlineData("admin", HttpStatusCode.OK)]
    public async Task SetupModuleRequiresAdministrator(string? token, HttpStatusCode expected)
    {
        Client.DefaultRequestHeaders.Authorization = token is null ? null : new("Bearer", token);
        using var response = await Client.GetAsync("/api/Plugins/Mcp/setup.mjs");
        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.OK)
        {
            Assert.Equal("text/javascript", response.Content.Headers.ContentType?.MediaType);
            Assert.Contains("api/Auth/Login", await response.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public void SetupPageAndNavigationAreAdministratorOnly()
    {
        var navigation = new McpNavigation();
        Assert.Equal("/Plugins/Mcp", navigation.Href);
        Assert.Equal(ServerNavigationSection.Integrations, navigation.Section);
        Assert.Equal(PluginAccessPolicy.Administrator, navigation.Access);
        // The host resolves plugin icons with a case-insensitive IconType parse; unknown names render no icon.
        Assert.True(Enum.TryParse<LANCommander.Server.UI.Controls.IconType>(navigation.Icon, true, out var icon));
        Assert.Equal(LANCommander.Server.UI.Controls.IconType.Plug, icon);
        Assert.Equal(typeof(McpPlugin).Assembly, new McpPages().Assembly);
        var route = Assert.Single(typeof(McpSetup).GetCustomAttributes(typeof(Microsoft.AspNetCore.Components.RouteAttribute), false)
            .Cast<Microsoft.AspNetCore.Components.RouteAttribute>());
        Assert.Equal(navigation.Href, route.Template);
        var access = Assert.Single(typeof(McpSetup).GetCustomAttributes(typeof(PluginAccessAttribute), false)
            .Cast<PluginAccessAttribute>());
        Assert.Equal(PluginAccessPolicy.Administrator, access.Policy);
    }

    [Fact]
    public void PluginIsServerOnlyAndAdministratorOnly()
    {
        var attribute = Assert.Single(typeof(McpPlugin).Assembly.GetCustomAttributes(typeof(LANCommanderPluginAttribute), false)
            .Cast<LANCommanderPluginAttribute>());
        Assert.Equal(PluginHost.Server, attribute.Hosts);
        Assert.Equal("2.2.1", attribute.MinHostVersion);
        Assert.False(new McpEndpoints().Access.IsSatisfiedBy(new ClaimsPrincipal(new ClaimsIdentity())));
    }
}

internal sealed class TestAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = Request.Headers.Authorization.ToString();
        if (token is not ("Bearer admin" or "Bearer user"))
            return Task.FromResult(AuthenticateResult.NoResult());
        var claims = new List<Claim> { new(ClaimTypes.Name, "test") };
        if (token == "Bearer admin")
            claims.Add(new(ClaimTypes.Role, "Administrator"));
        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name)), Scheme.Name)));
    }
}
