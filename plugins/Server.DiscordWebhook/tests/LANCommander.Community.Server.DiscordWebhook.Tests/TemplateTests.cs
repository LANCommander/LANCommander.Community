using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using LANCommander.SDK.Events;
using LANCommander.Server.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace LANCommander.Community.Server.DiscordWebhook.Tests;

public sealed class TemplateTests
{
    [Theory]
    [InlineData(ServerEventTypes.GameCreated, "Halo was added to the server.")]
    [InlineData(ServerEventTypes.ServerStarted, "Arena has started.")]
    [InlineData(ServerEventTypes.PlayStarted, "Aaron launched Halo.")]
    [InlineData(ServerEventTypes.PlayEnded, "Aaron stopped playing Halo.")]
    public void DefaultsProduceFriendlyMessages(string type, string expected)
    {
        var message = DiscordEventMessage.Create(StoreFixture.Event(type), null, "", new("Halo", "Aaron", "Arena"));
        Assert.Equal(expected, Assert.Single(message.Embeds!).Description);
    }

    [Fact]
    public void EveryCatalogueEventHasAValidDefaultAndExample()
    {
        foreach (var type in ServerEventTypes.All)
        {
            var sample = DiscordTemplates.Example(type);
            Assert.Equal(type, sample.Event.EventType);
            var message = DiscordEventMessage.Create(sample.Event, null, "", sample.Names);
            Assert.DoesNotContain("Unknown", Assert.Single(message.Embeds!).Description!);
            DiscordPayload.Serialize(message);
        }
    }

    [Fact]
    public void TokensAreNotRecursivelyExpandedAndUntrustedNamesCannotInjectFormattingOrMentions()
    {
        var value = StoreFixture.Event(ServerEventTypes.PlayStarted) with
        {
            Payload = JsonSerializer.SerializeToElement(new { UserName = "payload-secret", password = "private" })
        };
        var message = DiscordEventMessage.Create(value, null, "**{user.name}** launched {game.title}.",
            new("{user.name}", "**@everyone** <@123> [link](https://evil.example)\n\u202E"));
        var description = Assert.Single(message.Embeds!).Description!;
        Assert.Contains("**\\*\\*@\u200Beveryone\\*\\*", description);
        Assert.Contains("\u2039@\u200B123\u203A", description);
        Assert.Contains("\\[link\\]\\(https\\:\\/\\/evil\\.example\\)", description);
        Assert.EndsWith("launched \\{user\\.name\\}.", description);
        Assert.DoesNotContain("\n", description);
        Assert.DoesNotContain("\u202E", description, StringComparison.Ordinal);
        using var payload = JsonDocument.Parse(DiscordPayload.Serialize(message));
        Assert.Empty(payload.RootElement.GetProperty("allowed_mentions").GetProperty("parse").EnumerateArray());
        Assert.DoesNotContain("payload-secret", payload.RootElement.GetRawText());
        Assert.DoesNotContain("private", payload.RootElement.GetRawText());
    }

    [Fact]
    public void MissingValuesAndLiteralBracesAreExplicit()
    {
        var rendered = DiscordTemplates.Render(StoreFixture.Event(), "{{news}} {game.title} {user.name} {server.name} {resource.name}", new());
        Assert.Equal("{news} Unknown game Unknown player Unknown server Unknown resource", rendered);
    }

    [Theory]
    [InlineData("{password}")]
    [InlineData("{payload.Title}")]
    [InlineData("{game.title")]
    [InlineData("game.title}")]
    [InlineData("{}")]
    public async Task InvalidTemplatesFailBeforeSavingWithoutEchoingTheirContents(string template)
    {
        using var fixture = new StoreFixture();
        var error = await Assert.ThrowsAsync<ArgumentException>(() =>
            fixture.Store.SaveAsync(StoreFixture.Edit() with { MessageTemplate = template }, null));
        Assert.DoesNotContain(template, error.Message);
        Assert.Empty((await fixture.Store.GetAsync()).Subscriptions);
    }

    [Fact]
    public async Task BoundedExpansionsStayWithinDiscordLimitsWithoutSplittingEmojiOrEscapes()
    {
        var template = string.Concat(Enumerable.Repeat("{game.title}", 20)) + new string('x', 760);
        Assert.Equal(1000, template.Length);
        var names = new DiscordEventNames(string.Concat(Enumerable.Repeat("\U0001F3AE*@", 200)));
        var message = DiscordEventMessage.Create(StoreFixture.Event(), null, template, names);
        var description = Assert.Single(message.Embeds!).Description!;
        Assert.True(description.Length <= 4096);
        Assert.DoesNotContain("\uFFFD", JsonSerializer.Deserialize<DiscordMessage>(JsonSerializer.Serialize(message))!.Embeds![0].Description!);
        Assert.DoesNotContain("\\...", description);
        DiscordPayload.Serialize(message);
        using var fixture = new StoreFixture();
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Store.SaveAsync(
            StoreFixture.Edit() with { MessageTemplate = string.Concat(Enumerable.Repeat("{user.name}", 21)) }, null));
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Store.SaveAsync(
            StoreFixture.Edit() with { MessageTemplate = new string('x', 1001) }, null));
    }

    [Fact]
    public async Task LegacyStateLoadsWithoutTemplateAndKeepsItsOriginalMessageShape()
    {
        using var fixture = new StoreFixture();
        await fixture.Store.SaveAsync(StoreFixture.Edit() with { Content = "Literal {game.title}" }, null);
        var root = JsonNode.Parse(await File.ReadAllTextAsync(fixture.StatePath))!;
        root["Subscriptions"]![0]!.AsObject().Remove("MessageTemplate");
        await File.WriteAllTextAsync(fixture.StatePath, root.ToJsonString());
        fixture.Restart();
        Assert.Null(Assert.Single((await fixture.Store.GetAsync()).Subscriptions).MessageTemplate);
        await fixture.Store.EnqueueAsync(StoreFixture.Event(), null);
        var message = await DeliverAsync(fixture);
        Assert.Equal("Literal {game.title}", message.GetProperty("content").GetString());
        Assert.False(message.GetProperty("embeds")[0].TryGetProperty("description", out _));
    }

    [Fact]
    public async Task ConsumerResolvesAndPersistsNamesOnceRatherThanResolvingAgainOnDeliveryOrRestart()
    {
        using var fixture = new StoreFixture();
        await fixture.Store.SaveAsync(StoreFixture.Edit() with
        {
            EventTypes = [ServerEventTypes.PlayStarted], MessageTemplate = "{user.name} launched {game.title}."
        }, null);
        var value = StoreFixture.Event(ServerEventTypes.PlayStarted) with { ActorId = Guid.NewGuid() };
        var names = new Mock<IDiscordEventNameResolver>(MockBehavior.Strict);
        names.Setup(n => n.ResolveAsync(value, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DiscordEventNames("Halo", "Aaron"));
        var consumer = new DiscordEventConsumer(fixture.Store, NullLogger<DiscordEventConsumer>.Instance, names.Object);
        await consumer.HandleAsync(StoreFixture.Event(ServerEventTypes.UserLogin), default);
        names.VerifyNoOtherCalls();
        await consumer.HandleAsync(value, default);
        names.Verify(n => n.ResolveAsync(value, It.IsAny<CancellationToken>()), Times.Once);
        fixture.Restart();
        Assert.Equal("{user.name} launched {game.title}.",
            Assert.Single((await fixture.Store.GetAsync()).Subscriptions).MessageTemplate);
        var message = await DeliverAsync(fixture);
        Assert.Equal("Aaron launched Halo.", message.GetProperty("embeds")[0].GetProperty("description").GetString());
    }

    [Fact]
    public async Task ResolverUsesReadOnlyHostContractsAndDoesNotForwardAccountOrGameSecrets()
    {
        var gameId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var targetUserId = Guid.NewGuid();
        var serverId = Guid.NewGuid();
        var games = new Mock<IGameProvider>(MockBehavior.Strict);
        games.Setup(g => g.GetAsync(gameId, It.IsAny<CancellationToken>())).ReturnsAsync(new GameInfo
        {
            Id = gameId, Title = "Halo", Description = "private description", Notes = "secret note"
        });
        var users = new Mock<IUserDirectory>(MockBehavior.Strict);
        users.Setup(u => u.GetAsync(actorId, It.IsAny<CancellationToken>())).ReturnsAsync(new UserAccount
        {
            Id = actorId, UserName = "Aaron", Email = "private@example.invalid"
        });
        users.Setup(u => u.GetAsync(targetUserId, It.IsAny<CancellationToken>())).ReturnsAsync(new UserAccount
        {
            Id = targetUserId, UserName = "Target player"
        });
        var servers = new Mock<IServerProvider>(MockBehavior.Strict);
        servers.Setup(s => s.GetAsync(serverId, It.IsAny<CancellationToken>())).ReturnsAsync(new ServerInfo
        {
            Id = serverId, Name = "Arena", GameId = gameId, Arguments = "secret arguments"
        });
        var services = new ServiceCollection()
            .AddScoped(_ => games.Object).AddScoped(_ => users.Object).AddScoped(_ => servers.Object);
        await using var provider = services.BuildServiceProvider(validateScopes: true);
        var resolver = new DiscordEventNameResolver(provider.GetRequiredService<IServiceScopeFactory>());
        var play = StoreFixture.Event(ServerEventTypes.PlayStarted) with { TargetId = gameId, ActorId = actorId };
        Assert.Equal(new("Halo", "Aaron", null, "Halo"), await resolver.ResolveAsync(play, default));
        var server = play with { EventType = ServerEventTypes.ServerStarted, TargetType = "server", TargetId = serverId, ActorId = null };
        Assert.Equal(new("Halo", null, "Arena", "Arena"), await resolver.ResolveAsync(server, default));
        var user = play with { EventType = ServerEventTypes.UserCreated, TargetType = "user", TargetId = targetUserId };
        Assert.Equal(new(null, "Target player", null, "Target player"), await resolver.ResolveAsync(user, default));
    }

    [Fact]
    public async Task ResolverReturnsUnknownForDeletedResourceButDoesNotHideHostFailuresOrCancellation()
    {
        var value = StoreFixture.Event(ServerEventTypes.GameDeleted);
        var games = new Mock<IGameProvider>(MockBehavior.Strict);
        games.Setup(g => g.GetAsync(value.TargetId, It.IsAny<CancellationToken>())).ReturnsAsync((GameInfo?)null);
        await using var provider = new ServiceCollection().AddScoped(_ => games.Object).BuildServiceProvider();
        var resolver = new DiscordEventNameResolver(provider.GetRequiredService<IServiceScopeFactory>());
        Assert.Equal(new(), await resolver.ResolveAsync(value, default));
        games.Setup(g => g.GetAsync(value.TargetId, It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("host unavailable"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => resolver.ResolveAsync(value, default));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => resolver.ResolveAsync(value, canceled.Token));
    }

    [Fact]
    public async Task ResolverLooksUpToolAndRedistributableNamesWithoutUsingEventPayload()
    {
        var target = Guid.NewGuid();
        var tools = new Mock<IToolProvider>(MockBehavior.Strict);
        tools.Setup(t => t.GetAsync(target, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ToolInfo { Id = target, Name = "Mod manager", Notes = "private" });
        var redistributables = new Mock<IRedistributableProvider>(MockBehavior.Strict);
        redistributables.Setup(r => r.GetAsync(target, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RedistributableInfo { Id = target, Name = "Runtime", Notes = "private" });
        await using var provider = new ServiceCollection()
            .AddScoped(_ => tools.Object).AddScoped(_ => redistributables.Object).BuildServiceProvider();
        var resolver = new DiscordEventNameResolver(provider.GetRequiredService<IServiceScopeFactory>());
        var value = StoreFixture.Event(ServerEventTypes.ToolInstalled) with
        {
            TargetType = "tool", TargetId = target,
            Payload = JsonSerializer.SerializeToElement(new { Name = "payload-secret" })
        };
        Assert.Equal(new(null, null, null, "Mod manager"), await resolver.ResolveAsync(value, default));
        Assert.Equal(new(null, null, null, "Runtime"), await resolver.ResolveAsync(
            value with { EventType = ServerEventTypes.RedistributableInstalled, TargetType = "redistributable" }, default));
    }

    [Fact]
    public async Task PreviewAndSelectedEventTestUseSameTemplateAndSampleNamesWithoutHostLookups()
    {
        using var fixture = new StoreFixture();
        var administration = new DiscordAdministration(fixture.Store, new TestAuthentication(true, "Administrator"));
        var id = await administration.SaveAsync(StoreFixture.Edit() with { MessageTemplate = "" }, null);
        var preview = await administration.PreviewAsync(ServerEventTypes.PlayStarted, null, "");
        Assert.Empty((await fixture.Store.GetAsync()).Deliveries);
        await administration.TestExampleAsync(id, ServerEventTypes.PlayStarted);
        fixture.Restart();
        var message = await DeliverAsync(fixture);
        Assert.Equal(Assert.Single(preview.Embeds!).Description,
            message.GetProperty("embeds")[0].GetProperty("description").GetString());
        Assert.Equal(ServerEventTypes.PlayStarted, Assert.Single((await fixture.Store.GetAsync()).Deliveries).EventType);
        await Assert.ThrowsAsync<ArgumentException>(() => administration.PreviewAsync("unknown", null, ""));
        await Assert.ThrowsAsync<ArgumentException>(() => administration.TestExampleAsync(id, "unknown"));
    }

    private static async Task<JsonElement> DeliverAsync(StoreFixture fixture)
    {
        JsonElement message = default;
        using var client = StoreFixture.Client(async (request, token) =>
        {
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            message = json.RootElement.Clone();
            return new(HttpStatusCode.OK);
        });
        Assert.True(await fixture.Store.DeliverNextAsync(client, DateTimeOffset.UtcNow.AddSeconds(1)));
        return message;
    }
}
