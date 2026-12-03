using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using LANCommander.SDK.Plugins;
using LANCommander.Server.Plugins;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace LANCommander.Community.Server.Mcp.Tests;

public sealed class McpPluginFixture
{
    private readonly Type _entryPoint;

    public McpPluginFixture()
    {
        var pluginPath = Environment.GetEnvironmentVariable("LANCOMMANDER_MCP_PLUGIN_PATH")
            ?? Path.Combine(AppContext.BaseDirectory, "plugin", "LANCommander.Community.Server.Mcp.dll");
        var loadContext = new PluginLoadContext(pluginPath);
        var assembly = loadContext.LoadFromAssemblyPath(pluginPath);
        var attribute = Assert.Single(assembly.GetCustomAttributes(typeof(LANCommanderPluginAttribute), false)
            .Cast<LANCommanderPluginAttribute>());
        _entryPoint = attribute.EntryPoint;
    }

    public IPlugin CreatePlugin() => Assert.IsAssignableFrom<IPlugin>(Activator.CreateInstance(_entryPoint));
}

public abstract class McpTestContext(McpPluginFixture fixture) : IAsyncLifetime
{
    private WebApplication _app = null!;
    protected HttpClient Client = null!;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("test", _ => { });
        builder.Services.AddAuthorization();
        RegisterServices(builder.Services);
        fixture.CreatePlugin().ConfigureServices(builder.Services);
        _app = builder.Build();
        // Match LANCommander's BearerClaimsPrincipalMiddleware, which answers out-of-scope tokens with 403.
        _app.Use(async (context, next) =>
        {
            if ((await context.AuthenticateAsync()).Failure is TokenScopeException scope)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsync(scope.Message);
                return;
            }
            await next(context);
        });
        _app.UseAuthentication();
        _app.UseAuthorization();
        // Match LANCommander's host-enforced route-group authorization.
        foreach (var extension in _app.Services.GetServices<IServerEndpointExtension>())
        {
            var group = _app.MapGroup($"/api/Plugins/{extension.RoutePrefix}")
                .RequireAuthorization(policy => policy.RequireAuthenticatedUser()
                    .RequireAssertion(context => extension.Access.IsSatisfiedBy(context.User)));
            extension.MapEndpoints(group);
        }
        await _app.StartAsync();
        Client = _app.GetTestClient();
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "admin");
        Client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        Client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
    }

    /// <summary>
    /// Registers the plugin's services with the dependency injection container.
    /// </summary>
    /// <param name="services">The service collection used to register dependencies.</param>
    protected virtual void RegisterServices(IServiceCollection services) { }

    public async Task DisposeAsync()
    {
        Client?.Dispose();
        if (_app is not null)
            await _app.DisposeAsync();
    }

    protected async Task<JsonElement> Request(string method, object? parameters = null, bool initialize = true)
    {
        if (initialize && method != "initialize")
        {
            var initialization = await Request("initialize", new
            {
                protocolVersion = "2025-03-26",
                capabilities = new { },
                clientInfo = new { name = "integration-test", version = "1.0" }
            }, false);
            Client.DefaultRequestHeaders.Remove("MCP-Protocol-Version");
            Client.DefaultRequestHeaders.Add("MCP-Protocol-Version",
                initialization.GetProperty("result").GetProperty("protocolVersion").GetString());
        }
        using var response = await Client.PostAsJsonAsync("/api/Plugins/Mcp",
            new { jsonrpc = "2.0", id = 1, method, @params = parameters });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync();
        if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
            body = body.Split('\n').First(line => line.StartsWith("data: "))[6..];
        using var json = JsonDocument.Parse(body);
        return json.RootElement.Clone();
    }

    protected Task<JsonElement> Call(string name, object arguments) =>
        Request("tools/call", new { name, arguments });

    protected static JsonElement ToolContent(JsonElement response)
    {
        var result = response.GetProperty("result");
        Assert.False(result.TryGetProperty("isError", out var error) && error.GetBoolean(), result.ToString());
        using var document = JsonDocument.Parse(result.GetProperty("content")[0].GetProperty("text").GetString()!);
        return document.RootElement.Clone();
    }
}
