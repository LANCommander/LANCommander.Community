using System.IO.Compression;
using System.Reflection;
using System.Runtime.Loader;
using Bunit;
using LANCommander.SDK.Events;
using LANCommander.SDK.Plugins;
using LANCommander.Server.Plugins;
using LANCommander.Server.Plugins.Messaging;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;
using LANCommander.Server.UI.Controls;
using LANCommander.Server.UI.Extensions;
using DeliveriesPage = LANCommander.Community.Server.DiscordWebhook.Pages.Deliveries;
using DiscordPage = LANCommander.Community.Server.DiscordWebhook.Pages.Index;
using GeneralPage = LANCommander.Community.Server.DiscordWebhook.Pages.General;

namespace LANCommander.Community.Server.DiscordWebhook.Tests;

public sealed class HostIntegrationTests
{
    [Fact]
    public async Task EditingLegacySubscriptionDoesNotOptItIntoNameSharing()
    {
        using var fixture = new StoreFixture();
        var id = await fixture.Store.SaveAsync(StoreFixture.Edit(), null);
        await using var context = CreateContext(fixture);
        var editor = context.Render<GeneralPage>(p => p.Add(x => x.Id, id));
        editor.WaitForAssertion(() => Assert.Contains("Friendly event message", editor.Markup));
        Assert.False(editor.FindComponents<Switch>().Last().Instance.Value);
        Assert.Single(editor.FindComponents<TextArea>());
        Button(editor, "Save").Click();
        editor.WaitForAssertion(() => Assert.Contains(Notifications(context), n => n.Contains("Subscription saved")));
        Assert.Null(Assert.Single((await fixture.Store.GetAsync()).Subscriptions).MessageTemplate);
    }

    [Fact]
    public async Task EditorPreviewsCustomTemplatesWithoutSavingAndSendsSelectedExampleEvent()
    {
        using var fixture = new StoreFixture();
        await using var context = CreateContext(fixture);
        var editor = context.Render<GeneralPage>();
        editor.WaitForAssertion(() => Assert.Contains("Friendly event message", editor.Markup));
        await SetAsync(editor, "Player news", StoreFixture.Endpoint);
        await AddEventAsync(editor, ServerEventTypes.PlayStarted);
        var template = editor.FindComponents<TextArea>().Last().Instance;
        var picker = editor.FindComponent<Select<string>>().Instance;
        await editor.InvokeAsync(async () =>
        {
            await template.ValueChanged.InvokeAsync("{user.name} is now playing {game.title}!");
            await picker.ValueChanged.InvokeAsync(ServerEventTypes.PlayStarted);
        });
        Button(editor, "Preview message").Click();
        editor.WaitForAssertion(() => Assert.Contains("Example player is now playing Example game!",
            editor.Find("pre[aria-label='Example Discord message']").TextContent));
        Assert.Empty((await fixture.Store.GetAsync()).Subscriptions);
        Assert.Empty((await fixture.Store.GetAsync()).Deliveries);
        Button(editor, "Save and send test").Click();
        editor.WaitForAssertion(() => Assert.Contains(Notifications(context), n => n.Contains("test queued")));
        var snapshot = await fixture.Store.GetAsync();
        Assert.Equal("{user.name} is now playing {game.title}!", Assert.Single(snapshot.Subscriptions).MessageTemplate);
        Assert.Equal(ServerEventTypes.PlayStarted, Assert.Single(snapshot.Deliveries).EventType);
        Assert.DoesNotContain("synthetic-token", editor.Markup);
    }

    [Fact]
    public async Task EditorCreatesAndEditsWithoutRenderingSavedSecret()
    {
        using var fixture = new StoreFixture();
        await using var context = CreateContext(fixture);
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        var editor = context.Render<GeneralPage>();
        editor.WaitForAssertion(() => Assert.Contains("Webhook URL", editor.Markup));
        Assert.Equal("password", editor.Find("input[type=password]").GetAttribute("type"));
        await SetAsync(editor, "Release alerts", StoreFixture.Endpoint);
        await AddEventAsync(editor, ServerEventTypes.GameCreated);
        Button(editor, "Save").Click();
        editor.WaitForAssertion(() => Assert.EndsWith("/General", navigation.Uri));
        var saved = Assert.Single((await fixture.Store.GetAsync()).Subscriptions);
        Assert.Equal("Release alerts", saved.Name);
        Assert.Equal([ServerEventTypes.GameCreated], saved.EventTypes);
        Assert.Contains($"/Plugins/DiscordWebhooks/{saved.Id}/General", navigation.Uri);
        Assert.Contains(Notifications(context), n => n.Contains("Subscription saved"));
        Assert.DoesNotContain("synthetic-token", editor.Markup);

        var existing = context.Render<GeneralPage>(p => p.Add(x => x.Id, saved.Id));
        existing.WaitForAssertion(() => Assert.Contains($"Remove {ServerEventTypes.GameCreated}", existing.Markup));
        Assert.Contains("Leave blank to keep the saved URL", existing.Markup);
        Assert.DoesNotContain("synthetic-token", existing.Markup);
        Assert.Equal("", existing.Find("input[type=password]").GetAttribute("value") ?? "");
        await SetAsync(existing, "Updated alerts", null);
        Button(existing, "Save").Click();
        existing.WaitForAssertion(() => Assert.Equal(2, Notifications(context).Count(n => n.Contains("Subscription saved"))));
        Assert.Equal("Updated alerts", Assert.Single((await fixture.Store.GetAsync()).Subscriptions).Name);
        Assert.Equal(2, Assert.Single((await fixture.Store.GetAsync()).Subscriptions).Revision);
        Assert.DoesNotContain("synthetic-token", existing.Markup);
    }

    [Fact]
    public async Task SaveAndSendTestQueuesATestAndOpensDeliveries()
    {
        using var fixture = new StoreFixture();
        var id = await fixture.Store.SaveAsync(StoreFixture.Edit(), null);
        await using var context = CreateContext(fixture);
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        var editor = context.Render<GeneralPage>(p => p.Add(x => x.Id, id));
        editor.WaitForAssertion(() => Assert.Contains("Save and send test", editor.Markup));
        Button(editor, "Save and send test").Click();
        editor.WaitForAssertion(() => Assert.EndsWith($"/Plugins/DiscordWebhooks/{id}/Deliveries", navigation.Uri));
        var delivery = Assert.Single((await fixture.Store.GetAsync()).Deliveries);
        Assert.Equal(ServerEventTypes.Test, delivery.EventType);

        var deliveries = context.Render<DeliveriesPage>(p => p.Add(x => x.Id, id));
        deliveries.WaitForAssertion(() => Assert.Contains(ServerEventTypes.Test, deliveries.Markup));
        Assert.Contains("Pending", deliveries.Markup);
        Assert.Empty(deliveries.FindAll("form"));
        Assert.DoesNotContain("synthetic-token", deliveries.Markup);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ListSeparatesDeliveryInformationFromTable(bool hasSubscription)
    {
        using var fixture = new StoreFixture();
        if (hasSubscription)
            await fixture.Store.SaveAsync(StoreFixture.Edit(), null);
        await using var context = CreateContext(fixture);
        var page = context.Render<DiscordPage>();
        page.WaitForAssertion(() => Assert.Contains("Events are best-effort", page.Markup));
        var help = page.Find("span.lc-typography-secondary");
        Assert.True(help.PreviousElementSibling?.ClassList.Contains("lc-table"));
        Assert.Equal("display: block; margin-top: 16px;", help.GetAttribute("style"));
    }

    [Fact]
    public async Task ListShowsSubscriptionsAndSendsTestsFromRowActions()
    {
        using var fixture = new StoreFixture();
        var id = await fixture.Store.SaveAsync(StoreFixture.Edit(), null);
        await using var context = CreateContext(fixture);
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        var page = context.Render<DiscordPage>();
        page.WaitForAssertion(() => Assert.Contains("Community", page.Markup));
        Assert.Contains(page.FindAll("a"), a => a.TextContent == "Community" &&
            a.GetAttribute("href") == $"/Plugins/DiscordWebhooks/{id}/General");
        Assert.Contains(page.FindAll("a"), a => a.TextContent.Contains("Add subscription") &&
            a.GetAttribute("href") == "/Plugins/DiscordWebhooks/Add");
        Assert.Empty(page.FindAll("form"));
        Assert.DoesNotContain("synthetic-token", page.Markup);

        page.Find("button[aria-label='Actions for Community']").Click();
        page.WaitForAssertion(() => Assert.Contains("Send test", page.Markup));
        Button(page, "Send test").Click();
        page.WaitForAssertion(() => Assert.EndsWith($"/{id}/Deliveries", navigation.Uri));
        var delivery = Assert.Single((await fixture.Store.GetAsync()).Deliveries);
        Assert.Equal(id, delivery.SubscriptionId);
        Assert.Equal(ServerEventTypes.Test, delivery.EventType);
    }

    [Fact]
    public async Task DeletingAListSubscriptionRequiresConfirmationAndRemovesHistory()
    {
        using var fixture = new StoreFixture();
        var id = await fixture.Store.SaveAsync(StoreFixture.Edit(), null);
        await fixture.Store.QueueTestAsync(id);
        await using var context = CreateContext(fixture);
        var host = context.Render<ComponentHost>();
        var page = context.Render<DiscordPage>();
        page.WaitForAssertion(() => Assert.Contains("Community", page.Markup));
        page.Find("button[aria-label='Actions for Community']").Click();
        page.WaitForAssertion(() => Assert.Contains("Delete", page.Markup));
        Button(page, "Delete").Click();
        host.WaitForAssertion(() => Assert.Contains("A request already in progress cannot be recalled", host.Markup));
        host.FindAll(".lc-dialog-footer button").Single(b => b.TextContent.Trim() == "Delete").Click();
        page.WaitForAssertion(() => Assert.Contains("No Discord subscriptions configured", page.Markup));
        var snapshot = await fixture.Store.GetAsync();
        Assert.Empty(snapshot.Subscriptions);
        Assert.Empty(snapshot.Deliveries);
    }

    [Fact]
    public async Task ValidationErrorsAreVisibleAndDoNotEchoSubmittedSecret()
    {
        using var fixture = new StoreFixture();
        await using var context = CreateContext(fixture);
        var editor = context.Render<GeneralPage>();
        editor.WaitForAssertion(() => Assert.Contains("Webhook URL", editor.Markup));
        await SetAsync(editor, "Bad URL", "https://evil.example/synthetic-token");
        await AddEventAsync(editor, ServerEventTypes.GameCreated);
        Button(editor, "Save").Click();
        editor.WaitForAssertion(() => Assert.Contains(Notifications(context), n => n.Contains("Could not save the subscription")));
        Assert.DoesNotContain(Notifications(context), n => n.Contains("evil.example") || n.Contains("synthetic-token"));
        Assert.DoesNotContain("evil.example", editor.Markup);
        Assert.DoesNotContain("synthetic-token", editor.Markup);
        Assert.Null(editor.FindComponent<PasswordInput>().Instance.Value);
        Assert.Empty((await fixture.Store.GetAsync()).Subscriptions);
    }

    [Fact]
    public async Task PagesDoNotExposeSubscriptionsWhenAuthorizationFailsEvenWithoutRouter()
    {
        using var fixture = new StoreFixture();
        var id = await fixture.Store.SaveAsync(StoreFixture.Edit() with { Name = "Private administration" }, null);
        await using var context = CreateContext(fixture, "User");
        AssertDenied(context.Render<DiscordPage>());
        AssertDenied(context.Render<GeneralPage>(p => p.Add(x => x.Id, id)));
        AssertDenied(context.Render<DeliveriesPage>(p => p.Add(x => x.Id, id)));

        static void AssertDenied<T>(IRenderedComponent<T> page) where T : IComponent
        {
            page.WaitForAssertion(() => Assert.Contains("administrator access is required", page.Markup));
            Assert.DoesNotContain("Private administration", page.Markup);
            Assert.DoesNotContain("synthetic-token", page.Markup);
        }
    }

    [Fact]
    public async Task PluginRegistersFullStreamConsumerAndInitializesHostProvidedDataDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "discord-registration-" + Guid.NewGuid().ToString("N"));
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        var plugin = new DiscordPlugin();
        plugin.ConfigureServices(services);
        await using (var provider = services.BuildServiceProvider())
        {
            await plugin.InitializeAsync(new PluginContext
            {
                Services = provider, DataDirectory = root, Host = PluginHost.Server,
                Logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance
            }, default);
            var store = provider.GetRequiredService<DiscordStore>();
            await store.SaveAsync(StoreFixture.Edit(), null);
            var consumer = Assert.Single(provider.GetServices<IServerEventConsumer>());
            Assert.IsType<DiscordEventConsumer>(consumer);
            await consumer.HandleAsync(StoreFixture.Event(), default);
            Assert.Single((await store.GetAsync()).Deliveries);
            Assert.Single(provider.GetServices<IHostedService>(), service => service is DiscordDeliveryWorker);
            Assert.Single(provider.GetServices<IServerRouteAssemblyExtension>());
        }
        foreach (var file in Directory.GetFiles(root)) File.Delete(file);
        Directory.Delete(root);
    }

    [Fact]
    public async Task HostedWorkerDeliversAcceptedWorkAndStopsOnCancellation()
    {
        using var fixture = new StoreFixture();
        await fixture.QueueAsync();
        using var client = StoreFixture.Client((_, _) => Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)));
        using var worker = new DiscordDeliveryWorker(fixture.Store, client,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<DiscordDeliveryWorker>.Instance);
        await worker.StartAsync(default);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            while (Assert.Single((await fixture.Store.GetAsync(timeout.Token)).Deliveries).Status != "Delivered")
                await Task.Delay(20, timeout.Token);
        }
        finally { await worker.StopAsync(default); }
        Assert.True(worker.ExecuteTask!.IsCompleted);
    }

    [Fact]
    public void PackagedPluginLoadsWithSharedHostContractsAndAdminPageDiscovery()
    {
        var context = new SharedHostLoader();
        try
        {
            var package = Environment.GetEnvironmentVariable("DISCORD_TEST_PACKAGE");
            using var archive = package is null ? null : ZipFile.OpenRead(package);
            using var stream = archive is null
                ? File.OpenRead(typeof(DiscordPlugin).Assembly.Location)
                : archive.GetEntry("lib/net10.0/LANCommander.Community.Server.DiscordWebhook.dll")!.Open();
            using var extracted = new MemoryStream();
            stream.CopyTo(extracted);
            extracted.Position = 0;
            var assembly = context.LoadFromStream(extracted);
            var attribute = assembly.GetCustomAttribute<LANCommanderPluginAttribute>()!;
            Assert.Equal(DiscordPlugin.PluginId, attribute.Id);
            Assert.Equal("2.2.0-beta.4", attribute.MinHostVersion);
            Assert.Equal(PluginHost.Server, attribute.Hosts);
            var type = Assert.Single(assembly.GetTypes(), t => typeof(IPlugin).IsAssignableFrom(t) && !t.IsAbstract);
            var plugin = Assert.IsAssignableFrom<IPlugin>(Activator.CreateInstance(type));
            Assert.Equal("Discord webhooks", plugin.Name);
            var routed = assembly.GetTypes().Where(t => t.GetCustomAttributes<RouteAttribute>().Any()).ToArray();
            Assert.Single(routed, t => t.GetCustomAttributes<RouteAttribute>().Any(r => r.Template == "/Plugins/DiscordWebhooks"));
            Assert.Equal(3, routed.Length);
            Assert.All(routed, t => Assert.Equal(PluginAccessPolicy.Administrator, t.GetCustomAttribute<PluginAccessAttribute>()!.Policy));
            var services = new ServiceCollection();
            plugin.ConfigureServices(services);
            using var provider = services.BuildServiceProvider();
            var nav = Assert.Single(provider.GetServices<IServerNavigationExtension>());
            Assert.Equal(PluginAccessPolicy.Administrator, nav.Access);
            Assert.Equal("/Plugins/DiscordWebhooks", nav.Href);
            Assert.Equal(ServerNavigationSection.Integrations, nav.Section);
            Assert.Equal(nameof(LANCommander.Server.UI.Controls.IconType.ChatCircle), nav.Icon);
            Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IServerEventConsumer));
            Assert.DoesNotContain(services, descriptor => descriptor.ServiceType == typeof(IServerEventTransport));
        }
        finally { context.Unload(); }
    }

    private static BunitContext CreateContext(StoreFixture fixture, string role = "Administrator")
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddLogging();
        context.Services.AddLANCommanderServerUI();
        context.Services.AddSingleton(fixture.Store);
        context.Services.AddSingleton<AuthenticationStateProvider>(new TestAuthentication(true, role));
        context.Services.AddScoped<DiscordAdministration>();
        return context;
    }

    private static async Task SetAsync(IRenderedComponent<GeneralPage> editor, string name, string? url)
    {
        var nameInput = editor.FindComponents<TextInput>().First().Instance;
        var urlInput = editor.FindComponent<PasswordInput>().Instance;
        await editor.InvokeAsync(async () =>
        {
            await nameInput.ValueChanged.InvokeAsync(name);
            if (url is not null) await urlInput.ValueChanged.InvokeAsync(url);
        });
    }

    private static async Task AddEventAsync(IRenderedComponent<GeneralPage> editor, string eventType)
    {
        editor.Find(".lc-tags-input-search input").Change(eventType);
        await editor.InvokeAsync(() => { });
        editor.Find(".lc-tags-input").KeyDown("Enter");
        editor.WaitForAssertion(() => Assert.NotEmpty(editor.FindAll($"button[aria-label='Remove {eventType}']")));
    }

    // Radzen ships inside the host UI package as a runtime-only dependency, so read its toasts reflectively.
    private static IEnumerable<string> Notifications(BunitContext context)
    {
        var type = Type.GetType("Radzen.NotificationService, Radzen.Blazor", throwOnError: true)!;
        var service = context.Services.GetRequiredService(type);
        var messages = (System.Collections.IEnumerable)type.GetProperty("Messages")!.GetValue(service)!;
        return messages.Cast<object>().Select(message =>
            $"{message.GetType().GetProperty("Summary")!.GetValue(message)} {message.GetType().GetProperty("Detail")!.GetValue(message)}").ToArray();
    }

    private static AngleSharp.Dom.IElement Button<T>(IRenderedComponent<T> page, string text) where T : IComponent =>
        page.FindAll("button").Single(button => button.TextContent.Trim() == text);

    private sealed class SharedHostLoader() : AssemblyLoadContext(isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName assemblyName) => Default.LoadFromAssemblyName(assemblyName);
    }
}
