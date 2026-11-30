using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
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

    [Theory]
    [InlineData("lc_pat_admin_mcp", HttpStatusCode.OK)]
    [InlineData("lc_pat_admin_api", HttpStatusCode.OK)]
    [InlineData("lc_pat_user_mcp", HttpStatusCode.Forbidden)]
    [InlineData("lc_pat_admin_other", HttpStatusCode.Forbidden)]
    [InlineData("lc_pat_revoked", HttpStatusCode.Unauthorized)]
    public async Task PersonalAccessTokensFollowHostScopeAndAdministratorRules(string token, HttpStatusCode expected)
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
    public async Task DiscoveryExposesExpectedToolsAndSafetyAnnotations()
    {
        var response = await Request("tools/list");
        var tools = response.GetProperty("result").GetProperty("tools").EnumerateArray().ToArray();
        string[] expectedNames =
        [
            "create_game", "create_game_version", "create_redistributable", "create_server", "create_taxonomy", "create_tool",
            "delete_game", "delete_game_version", "delete_redistributable", "delete_server", "delete_taxonomy", "delete_tool",
            "get_game", "get_game_version", "get_game_links", "get_metadata", "get_redistributable", "get_server", "get_taxonomy",
            "get_tool", "list_games", "list_game_versions", "list_metadata_providers", "list_redistributables", "list_servers",
            "list_taxonomy", "list_tools", "rename_taxonomy", "search_metadata", "set_game_links", "update_game",
            "update_game_version", "update_redistributable", "update_server", "update_tool"
        ];
        var names = tools.Select(x => x.GetProperty("name").GetString()!).ToArray();
        Assert.Equal(35, tools.Length);
        Assert.Equal(tools.Length, names.Distinct().Count());
        Assert.Equal(expectedNames.OrderBy(x => x), names.OrderBy(x => x));
        Assert.All(tools, tool =>
        {
            var schema = tool.GetProperty("inputSchema");
            Assert.Equal("object", schema.GetProperty("type").GetString());
            Assert.Equal(System.Text.Json.JsonValueKind.Object, schema.GetProperty("properties").ValueKind);
        });
        var read = tools.Single(x => x.GetProperty("name").GetString() == "list_games");
        Assert.True(read.GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
        var delete = tools.Single(x => x.GetProperty("name").GetString() == "delete_game");
        Assert.True(delete.GetProperty("annotations").GetProperty("destructiveHint").GetBoolean());
        Assert.DoesNotContain(tools, x => x.GetProperty("name").GetString()!.Contains("script"));
        var create = tools.Single(x => x.GetProperty("name").GetString() == "create_game");
        Assert.Contains("game", create.GetProperty("inputSchema").GetProperty("properties").ToString());
        AssertSchemaProperties(tools, "get_game", "id");
        AssertSchemaProperties(tools, "set_game_links", "gameId", "kind", "ids");
        AssertSchemaProperties(tools, "search_metadata", "providerName", "search", "offset", "limit");
    }

    private static void AssertSchemaProperties(JsonElement[] tools, string name, params string[] expectedProperties)
    {
        var properties = tools.Single(x => x.GetProperty("name").GetString() == name)
            .GetProperty("inputSchema").GetProperty("properties");
        var propertyNames = properties.EnumerateObject().Select(x => x.Name);
        Assert.All(expectedProperties, property => Assert.Contains(property, propertyNames));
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
            var module = await response.Content.ReadAsStringAsync();
            Assert.Contains("export async function copy", module);
            Assert.DoesNotContain("api/Auth/Login", module);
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
    // Mirrors LANCommander 2.2's PersonalAccessTokenAuthenticationHandler: lc_pat_ tokens carry the
    // owner's current roles plus scope claims, and a live token used outside its scopes fails.
    private static readonly Dictionary<string, (bool Administrator, string Scopes)> PersonalAccessTokens = new()
    {
        ["lc_pat_admin_mcp"] = (true, "plugin:Mcp"),
        ["lc_pat_admin_api"] = (true, "api"),
        ["lc_pat_admin_other"] = (true, "plugin:McpAdmin"),
        ["lc_pat_user_mcp"] = (false, "plugin:Mcp"),
    };

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = Request.Headers.Authorization.ToString();
        if (token.StartsWith("Bearer lc_pat_", StringComparison.Ordinal))
            return Task.FromResult(AuthenticatePersonalAccessToken(token["Bearer ".Length..]));
        if (token is not ("Bearer admin" or "Bearer user"))
            return Task.FromResult(AuthenticateResult.NoResult());
        var claims = new List<Claim> { new(ClaimTypes.Name, "test") };
        if (token == "Bearer admin")
            claims.Add(new(ClaimTypes.Role, "Administrator"));
        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name)), Scheme.Name)));
    }

    private AuthenticateResult AuthenticatePersonalAccessToken(string secret)
    {
        if (!PersonalAccessTokens.TryGetValue(secret, out var token))
            return AuthenticateResult.Fail("The personal access token is invalid or has expired.");
        var scopes = token.Scopes.Split(' ');
        if (!scopes.Contains("api") && !scopes.Any(scope => scope.StartsWith("plugin:", StringComparison.Ordinal)
                && Request.Path.StartsWithSegments("/api/Plugins/" + scope["plugin:".Length..], StringComparison.OrdinalIgnoreCase)))
            return AuthenticateResult.Fail(new TokenScopeException());
        var claims = new List<Claim> { new(ClaimTypes.Name, "token-owner"), new("lc:pat", Guid.NewGuid().ToString()) };
        if (token.Administrator)
            claims.Add(new(ClaimTypes.Role, "Administrator"));
        claims.AddRange(scopes.Select(scope => new Claim("scope", scope)));
        return AuthenticateResult.Success(new AuthenticationTicket(
            new ClaimsPrincipal(new ClaimsIdentity(claims, "PersonalAccessToken")), Scheme.Name));
    }
}

internal sealed class TokenScopeException() : Exception("The personal access token is not valid for this resource.");
