using Bunit;
using System.Reflection;
using LANCommander.Community.Server.Mcp;
using LANCommander.Community.Server.Mcp.Pages;
using LANCommander.Server.UI.Controls;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using Xunit;

namespace LANCommander.Community.Server.Mcp.Tests;

public sealed class McpSetupTests : BunitContext
{
    public McpSetupTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        ComponentFactories.AddStub<PageHeader>();
        ComponentFactories.AddStub<PageContent>(parameters => parameters.Get(x => x.ChildContent) ?? (_ => { }));
        ComponentFactories.AddStub<Flex>(parameters => parameters.Get(x => x.ChildContent) ?? (_ => { }));
        ComponentFactories.AddStub<Alert>(parameters => parameters.Get(x => x.ChildContent) ?? (_ => { }));
        ComponentFactories.AddStub<Checkbox>();
        ComponentFactories.AddStub<Button>(parameters => builder =>
        {
            builder.OpenElement(0, "button");
            if (parameters.TryGetValue("aria-label", out var label))
                builder.AddAttribute(1, "aria-label", label);
            if (parameters.TryGetValue(nameof(Button.OnClick), out var onClick))
                builder.AddAttribute(2, "onclick", (EventCallback<MouseEventArgs>)onClick);
            if (parameters.TryGetValue(nameof(Button.ChildContent), out var content))
                builder.AddContent(3, (RenderFragment)content);
            builder.CloseElement();
        });
        ComponentFactories.AddStub<Tabs>(parameters => builder =>
        {
            builder.OpenElement(0, "div");
            builder.AddAttribute(1, "class", "tabs-stub");
            builder.AddAttribute(2, "data-render-all", parameters.Get(x => x.RenderAll).ToString());
            builder.AddContent(3, parameters.Get(x => x.ChildContent));
            builder.CloseElement();
        });
        ComponentFactories.AddStub<Tab>(parameters => builder =>
        {
            builder.OpenElement(0, "section");
            builder.AddAttribute(1, "class", "tab-stub");
            builder.OpenElement(2, "h3");
            builder.AddAttribute(3, "class", "tab-title");
            builder.AddContent(4, parameters.Get(x => x.Title));
            builder.CloseElement();
            builder.AddContent(5, parameters.Get(x => x.ChildContent));
            builder.CloseElement();
        });
    }

    [Fact]
    public void PluginReportsTheFullAssemblyInformationalVersion()
    {
        var assembly = typeof(McpPlugin).Assembly;
        var expected = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;

        Assert.Equal(expected, new McpPlugin().Version);
    }

[Fact]
    public void TokenStepUsesHostPersonalAccessTokensWithoutCollectingCredentials()
    {
        var cut = Render<McpSetup>();
        Assert.Equal("http://localhost/Profile/AccessTokens", cut.Find("#mcp-access-tokens-link").GetAttribute("href"));
        var text = Normalize(cut.Markup);
        Assert.Contains("Specific plugins", text);
        Assert.Contains("plugin:Mcp", text);
        Assert.Contains("lc_pat_", text);
        Assert.Empty(cut.FindAll("form"));
        Assert.Empty(cut.FindAll("input[type=password]"));
        Assert.Empty(cut.FindAll("input[name=username]"));
        Assert.DoesNotContain("refresh token", text);
        Assert.Empty(JSInterop.Invocations);
    }

    [Fact]
    public async Task ClipboardFailureIsVisibleWithoutEchoingDetails()
    {
        var module = JSInterop.SetupModule("http://localhost/api/Plugins/Mcp/setup.mjs");
        module.SetupVoid("copy", _ => true).SetException(new JSException("Do not display clipboard details"));
        var cut = Render<McpSetup>();
        await cut.Find("button[aria-label='Copy MCP endpoint']").ClickAsync(new MouseEventArgs());
        Assert.Contains("Could not access the clipboard", cut.Markup);
        Assert.DoesNotContain("Do not display clipboard details", cut.Markup);
        Assert.Empty(cut.FindAll("p[role=status]"));
    }

    [Fact]
    public void ClientTabsRenderInOrderWithPlaceholderSnippets()
    {
        var cut = Render<McpSetup>();
        Assert.Equal("True", cut.Find(".tabs-stub").GetAttribute("data-render-all"));
        Assert.Equal(
            ["GitHub Copilot app", "Claude Code", "Codex", "General"],
            cut.FindAll(".tab-title").Select(x => x.TextContent));

        var tabs = cut.FindAll(".tab-stub");
        Assert.Contains("copilot mcp add --transport http", tabs[0].TextContent);
        Assert.Contains("Customize", tabs[0].TextContent);
        Assert.DoesNotContain(".vscode/mcp.json", tabs[0].TextContent);
        Assert.Contains("not verified that the form accepts an HTTP header", tabs[0].TextContent);
        Assert.Contains("Alternative: configure it through Copilot CLI", tabs[0].TextContent);
        Assert.Contains("check that LANCommander tools work in the app", Normalize(tabs[0].TextContent));
        Assert.Contains("does not say which environment the ChatGPT desktop app reads", Normalize(tabs[2].TextContent));
        Assert.Contains("claude mcp add --transport http --scope user lancommander \"http://localhost/api/Plugins/Mcp\"", tabs[1].TextContent);
        Assert.Contains("${LANCOMMANDER_TOKEN}", tabs[1].TextContent);
        Assert.Contains("--bearer-token-env-var LANCOMMANDER_TOKEN", tabs[2].TextContent);
        Assert.Contains("codex mcp login", tabs[2].TextContent);
        Assert.Contains(".vscode/mcp.json", tabs[3].TextContent);
        Assert.Contains("Streamable HTTP", tabs[3].TextContent);

        foreach (var link in cut.FindAll("a[target=_blank]"))
        {
            Assert.StartsWith("https://", link.GetAttribute("href"));
            Assert.Equal("noopener noreferrer", link.GetAttribute("rel"));
        }
        Assert.Empty(JSInterop.Invocations);
    }

    [Fact]
    public void LocalhostSessionWarnsThatClientsNeedReachableAddress()
    {
        var cut = Render<McpSetup>();
        Assert.Contains("http://localhost/api/Plugins/Mcp", cut.Find("pre[aria-label='MCP endpoint']").TextContent);
        Assert.Contains("only works for an MCP client on the LANCommander server itself", cut.Markup);
    }

    [Fact]
    public void AddressOverrideUpdatesAllSnippetsWithPathBase()
    {
        var cut = Render<McpSetup>();
        cut.Find("input[name=baseAddress]").Change("https://games.example.com/lc");
        const string expected = "https://games.example.com/lc/api/Plugins/Mcp";
        Assert.Equal(expected, cut.Find("pre[aria-label='MCP endpoint']").TextContent);
        var snippets = cut.FindAll("pre code").Select(x => x.TextContent).ToList();
        Assert.All(snippets.Where(x => x.Contains("http")), x => Assert.Contains(expected, x));
        Assert.DoesNotContain("http://localhost/api/Plugins/Mcp", string.Join("\n", snippets));
        Assert.DoesNotContain("only works for an MCP client", cut.Markup);
        Assert.DoesNotContain("sent unencrypted", cut.Markup);
    }

    [Fact]
    public void InvalidAddressOverrideFallsBackToDetectedAddress()
    {
        var cut = Render<McpSetup>();
        cut.Find("input[name=baseAddress]").Change("https://admin:secret@games.example.com/");
        Assert.Contains("Do not include a username or password", cut.Markup);
        Assert.Equal("http://localhost/api/Plugins/Mcp", cut.Find("pre[aria-label='MCP endpoint']").TextContent);
        Assert.DoesNotContain("secret@", string.Join("\n", cut.FindAll("pre code").Select(x => x.TextContent)));
    }

    [Fact]
    public async Task SnippetCopyButtonCopiesExactSnippetAndShowsFeedback()
    {
        var module = JSInterop.SetupModule("http://localhost/api/Plugins/Mcp/setup.mjs");
        module.SetupVoid("copy", _ => true).SetVoidResult();
        var cut = Render<McpSetup>();
        await cut.Find("button[aria-label='Copy Codex config.toml']").ClickAsync(new MouseEventArgs());
        var copy = Assert.Single(module.Invocations["copy"]);
        Assert.Equal(McpClientConfiguration.CodexConfiguration("http://localhost/api/Plugins/Mcp"), copy.Arguments[0]);
        Assert.Contains("Copied Codex config.toml to clipboard.", cut.Find("p[role=status]").TextContent);
    }

    [Fact]
    public async Task ClipboardFailureIsVisibleWithoutLeakingException()
    {
        var module = JSInterop.SetupModule("http://localhost/api/Plugins/Mcp/setup.mjs");
        module.SetupVoid("copy", _ => true).SetException(new JSException("private error details"));
        var cut = Render<McpSetup>();
        await cut.Find("button[aria-label='Copy Codex config.toml']").ClickAsync(new MouseEventArgs());

        Assert.Contains("Could not access the clipboard", cut.Markup);
        Assert.DoesNotContain("private error details", cut.Markup);
        Assert.Empty(cut.FindAll("p[role=status]"));
    }

    private static string Normalize(string text) => System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ");

}